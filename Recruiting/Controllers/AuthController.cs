using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Recruiting.Interfaces;
using Recruiting.Shared.DTOs;

namespace Recruiting.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly IAuthService _authService;

    public AuthController(IAuthService authService)
    {
        _authService = authService;
    }

    [HttpPost("register")]
    public async Task<IActionResult> Register([FromBody] RegisterRequest request)
    {
        var (success, error, user) = await _authService.RegisterAsync(request);
        if (!success)
        {
            return BadRequest(new ApiError("REGISTRATION_FAILED", error ?? "Ошибка регистрации"));
        }

        return Ok(user);
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        var (success, error, user) = await _authService.LoginAsync(request);
        if (!success)
        {
            return BadRequest(new ApiError("LOGIN_FAILED", error ?? "Неверный логин или пароль"));
        }

        return Ok(user);
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout()
    {
        await _authService.LogoutAsync();
        return Ok(new OperationResult(true, "Успешный выход из системы"));
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<IActionResult> GetCurrentUser()
    {
        var profile = await _authService.GetCurrentUserProfileAsync();
        if (profile == null)
        {
            return Unauthorized(new ApiError("UNAUTHORIZED", "Сессия не найдена"));
        }

        return Ok(profile);
    }

    [HttpPost("change-password")]
    [Authorize]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request)
    {
        var (success, error) = await _authService.ChangePasswordAsync(request);
        if (!success)
            return BadRequest(new ApiError("CHANGE_PASSWORD_FAILED", error ?? "Ошибка смены пароля"));
        return Ok(new OperationResult(true, "Пароль успешно изменён"));
    }

    [HttpPost("avatar")]
    [Authorize]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> UploadAvatar(IFormFile file, CancellationToken ct)
    {
        var (success, error, url) = await _authService.UploadAvatarAsync(file, ct);
        if (!success)
            return BadRequest(new ApiError("AVATAR_UPLOAD_FAILED", error ?? "Ошибка загрузки аватарки"));
        return Ok(new { avatarUrl = url });
    }

    [HttpGet("avatar/{userId:int}")]
    [AllowAnonymous]
    public async Task<IActionResult> GetAvatar(int userId, CancellationToken ct)
    {
        var result = await _authService.GetAvatarAsync(userId, ct);
        if (result == null || result.Value.Stream == null)
            return NotFound();
        return File(result.Value.Stream, result.Value.ContentType);
    }

    [HttpDelete("avatar")]
    [Authorize]
    public async Task<IActionResult> DeleteAvatar(CancellationToken ct)
    {
        var ok = await _authService.DeleteAvatarAsync(ct);
        if (!ok)
            return BadRequest(new ApiError("AVATAR_DELETE_FAILED", "Не удалось удалить аватарку"));
        return Ok();
    }
    [HttpGet("users")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> GetUsers([FromServices] Recruiting.Models.DataBaseContext db)
    {
        var users = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(
            db.Users.Include(u => u.Role).Select(u => new UserProfileDTO(
                u.Id,
                u.Email,
                u.UserName,
                u.Role.Name,
                u.IsActive,
                u.CreatedAt
            ))
        );
        return Ok(users);
    }

    [HttpPut("users/{id:int}/role")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> ChangeUserRole(int id, [FromQuery] int roleId, [FromServices] Recruiting.Models.DataBaseContext db)
    {
        var user = await db.Users.FindAsync(id);
        if (user == null) return NotFound(new ApiError("NOT_FOUND", "Пользователь не найден"));

        user.RoleId = roleId; // 1 = Admin, 2 = Hr
        await db.SaveChangesAsync();
        return Ok(new OperationResult(true, "Роль пользователя обновлена"));
    }
}