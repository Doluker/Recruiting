using Recruiting.Shared.DTOs;

namespace Recruiting.Interfaces;

public interface IUserSettingsService
{
    Task<UserSettingsDTO> GetSettingsAsync(CancellationToken ct = default);
    Task<UserSettingsDTO> UpdateSettingsAsync(UpdateUserSettingsRequest request, CancellationToken ct = default);
    Task<bool> DeleteHhTokenAsync(CancellationToken ct = default);
    Task<string?> GetDecryptedHhTokenAsync(int userId, CancellationToken ct = default);
}
