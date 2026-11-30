using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using Recruiting.Interfaces;
using Recruiting.Models;
using Recruiting.Shared.DTOs;
using Recruiting.Shared.Enums;

namespace Recruiting.Services;

public class AuthService : IAuthService
{
    private readonly DataBaseContext _db;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ICurrentUserService _currentUser;
    private readonly IStorageService _storage;

    public AuthService(
        DataBaseContext db,
        IHttpContextAccessor httpContextAccessor,
        ICurrentUserService currentUser,
        IStorageService storage)
    {
        _db = db;
        _httpContextAccessor = httpContextAccessor;
        _currentUser = currentUser;
        _storage = storage;
    }

    public async Task<(bool Success, string? Error, UserDTO? User)> RegisterAsync(RegisterRequest request)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var normalizedUserName = request.UserName.Trim();

        if (await _db.Users.AnyAsync(u => u.Email.ToLower() == normalizedEmail))
            return (false, "Пользователь с таким Email уже зарегистрирован", null);

        if (await _db.Users.AnyAsync(u => u.UserName.ToLower() == normalizedUserName.ToLower()))
            return (false, "Имя пользователя уже занято", null);

        var user = new User
        {
            Email = normalizedEmail,
            UserName = normalizedUserName,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),
            RoleId = (int)RoleEnum.Hr, // Все новые регистрации — HR
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

        _db.Users.Add(user);
        await _db.SaveChangesAsync();

        // Загружаем пользователя с ролью для создания сессии
        var role = await _db.Roles.FindAsync(user.RoleId);
        var roleName = role?.Name ?? "HR";

        await SignInUserAsync(user.Id, user.UserName, user.Email, roleName);

        return (true, null, new UserDTO(user.Id, user.Email, user.UserName, roleName));
    }

    public async Task<(bool Success, string? Error, UserDTO? User)> LoginAsync(LoginRequest request)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();

        var user = await _db.Users
            .Include(u => u.Role)
            .FirstOrDefaultAsync(u => u.Email.ToLower() == normalizedEmail);

        if (user == null || !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
            return (false, "Неверный email или пароль", null);

        if (!user.IsActive)
            return (false, "Аккаунт заблокирован", null);

        await SignInUserAsync(user.Id, user.UserName, user.Email, user.Role.Name);

        return (true, null, new UserDTO(user.Id, user.Email, user.UserName, user.Role.Name));
    }

    public async Task LogoutAsync()
    {
        var httpContext = _httpContextAccessor.HttpContext;
        if (httpContext != null)
        {
            await httpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        }
    }

    public async Task<UserProfileDTO?> GetCurrentUserProfileAsync()
    {
        if (!_currentUser.UserId.HasValue)
            return null;

        var user = await _db.Users
            .Include(u => u.Role)
            .FirstOrDefaultAsync(u => u.Id == _currentUser.UserId.Value);

        if (user == null)
            return null;

        return new UserProfileDTO(
            user.Id,
            user.Email,
            user.UserName,
            user.Role.Name,
            user.IsActive,
            user.CreatedAt,
            string.IsNullOrEmpty(user.AvatarKey) ? null : $"/api/auth/avatar/{user.Id}"
        );
    }

    public async Task<(bool Success, string? Error)> ChangePasswordAsync(ChangePasswordRequest request)
    {
        if (!_currentUser.UserId.HasValue)
            return (false, "Пользователь не авторизован");

        if (string.IsNullOrWhiteSpace(request.NewPassword) || request.NewPassword.Length < 6)
            return (false, "Новый пароль должен содержать минимум 6 символов");

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == _currentUser.UserId.Value);
        if (user == null)
            return (false, "Пользователь не найден");

        if (!BCrypt.Net.BCrypt.Verify(request.OldPassword, user.PasswordHash))
            return (false, "Текущий пароль указан неверно");

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.NewPassword);
        await _db.SaveChangesAsync();
        return (true, null);
    }

    public async Task<(bool Success, string? Error, string? AvatarUrl)> UploadAvatarAsync(IFormFile file, CancellationToken ct = default)
    {
        if (!_currentUser.UserId.HasValue)
            return (false, "Пользователь не авторизован", null);

        if (file == null || file.Length == 0)
            return (false, "Файл не выбран", null);

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == _currentUser.UserId.Value, ct);
        if (user == null)
            return (false, "Пользователь не найден", null);

        await using var stream = file.OpenReadStream();
        var key = await _storage.UploadAsync(stream, $"avatar_{user.Id}_{file.FileName}", file.ContentType, file.Length, ct);
        user.AvatarKey = key;
        await _db.SaveChangesAsync(ct);

        return (true, null, $"/api/auth/avatar/{user.Id}");
    }

    public async Task<(Stream? Stream, string ContentType)?> GetAvatarAsync(int userId, CancellationToken ct = default)
    {
        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user == null || string.IsNullOrWhiteSpace(user.AvatarKey))
            return null;

        var stream = await _storage.DownloadAsync(user.AvatarKey, ct);
        var ext = Path.GetExtension(user.AvatarKey).ToLowerInvariant();
        var contentType = ext switch
        {
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => "image/jpeg"
        };
        return (stream, contentType);
    }

    public async Task<bool> DeleteAvatarAsync(CancellationToken ct = default)
    {
        if (!_currentUser.UserId.HasValue)
            return false;

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == _currentUser.UserId.Value, ct);
        if (user == null)
            return false;

        user.AvatarKey = null;
        await _db.SaveChangesAsync(ct);
        return true;
    }

    private async Task SignInUserAsync(int userId, string userName, string email, string roleName)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(ClaimTypes.Name, userName),
            new(ClaimTypes.Email, email),
            new(ClaimTypes.Role, roleName)
        };

        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        var principal = new ClaimsPrincipal(identity);

        var authProperties = new AuthenticationProperties
        {
            IsPersistent = true,
            ExpiresUtc = DateTimeOffset.UtcNow.AddDays(14)
        };

        var httpContext = _httpContextAccessor.HttpContext;
        if (httpContext != null)
        {
            await httpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                principal,
                authProperties);
        }
    }
}