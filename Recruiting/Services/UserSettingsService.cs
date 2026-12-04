using System.Security.Cryptography;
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

    public async Task DeleteHhTokenAsync(CancellationToken ct = default)
    {
        var userId = _currentUser.UserId ?? throw new UnauthorizedAccessException();

        var setting = await _db.UserSettings.FirstOrDefaultAsync(s => s.UserId == userId, ct);
        if (setting == null || setting.HhTokenEncrypted == null) return;

        setting.HhTokenEncrypted = null;
        setting.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
    }

    public async Task<string?> GetDecryptedHhTokenAsync(int userId, CancellationToken ct = default)
    {
        var setting = await _db.UserSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.UserId == userId, ct);

        if (string.IsNullOrWhiteSpace(setting?.HhTokenEncrypted))
            return null;

        try
        {
            return _protector.Unprotect(setting.HhTokenEncrypted);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    public async Task SaveHhTokenForUserAsync(int userId, string token, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);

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
