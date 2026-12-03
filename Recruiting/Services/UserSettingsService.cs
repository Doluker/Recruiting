using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Recruiting.Interfaces;
using Recruiting.Models;
using Recruiting.Shared.DTOs;

namespace Recruiting.Services;

public class UserSettingsService : IUserSettingsService
{
    private readonly DataBaseContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly IDataProtector _protector;

    public UserSettingsService(
        DataBaseContext db,
        ICurrentUserService currentUser,
        IDataProtectionProvider dataProtectionProvider)
    {
        _db = db;
        _currentUser = currentUser;
        _protector = dataProtectionProvider.CreateProtector("RecruitFlow.UserSettings.HhToken.v1");
    }

    public async Task<UserSettingsDTO> GetSettingsAsync(CancellationToken ct = default)
    {
        var userId = _currentUser.UserId ?? throw new UnauthorizedAccessException();

        var setting = await _db.UserSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.UserId == userId, ct);

        if (setting == null)
        {
            return new UserSettingsDTO(0, false, DateTime.UtcNow);
        }

        return new UserSettingsDTO(
            setting.Id,
            !string.IsNullOrWhiteSpace(setting.HhTokenEncrypted),
            setting.UpdatedAt);
    }

    public async Task<UserSettingsDTO> UpdateSettingsAsync(UpdateUserSettingsRequest request, CancellationToken ct = default)
    {
        var userId = _currentUser.UserId ?? throw new UnauthorizedAccessException();

        var setting = await _db.UserSettings.FirstOrDefaultAsync(s => s.UserId == userId, ct);
        if (setting == null)
        {
            setting = new UserSetting
            {
                UserId = userId,
                UpdatedAt = DateTime.UtcNow
            };
            _db.UserSettings.Add(setting);
        }

        if (string.IsNullOrWhiteSpace(request.HhToken))
        {
            setting.HhTokenEncrypted = null;
        }
        else
        {
            setting.HhTokenEncrypted = _protector.Protect(request.HhToken.Trim());
        }

        setting.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        return new UserSettingsDTO(
            setting.Id,
            !string.IsNullOrWhiteSpace(setting.HhTokenEncrypted),
            setting.UpdatedAt);
    }

    public async Task<bool> DeleteHhTokenAsync(CancellationToken ct = default)
    {
        var userId = _currentUser.UserId ?? throw new UnauthorizedAccessException();

        var setting = await _db.UserSettings.FirstOrDefaultAsync(s => s.UserId == userId, ct);
        if (setting == null) return true;

        setting.HhTokenEncrypted = null;
        setting.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<string?> GetDecryptedHhTokenAsync(int userId, CancellationToken ct = default)
    {
        var setting = await _db.UserSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.UserId == userId, ct);

        if (string.IsNullOrWhiteSpace(setting?.HhTokenEncrypted))
            return null;

        return _protector.Unprotect(setting.HhTokenEncrypted);
    }

    public async Task SaveHhTokenForUserAsync(int userId, string token, CancellationToken ct = default)
    {
        var setting = await _db.UserSettings.FirstOrDefaultAsync(s => s.UserId == userId, ct);
        if (setting == null)
        {
            setting = new UserSetting { UserId = userId, UpdatedAt = DateTime.UtcNow };
            _db.UserSettings.Add(setting);
        }

        setting.HhTokenEncrypted = _protector.Protect(token.Trim());
        setting.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
    }
}
