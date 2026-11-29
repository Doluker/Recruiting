using Recruiting.Shared.DTOs;

namespace Recruiting.Client.Interfaces;

public interface IUserSettingsServiceClient
{
    Task<UserSettingsDTO?> GetSettingsAsync();
    Task<(UserSettingsDTO? Data, string? Error)> UpdateSettingsAsync(UpdateUserSettingsRequest request);
    Task<(bool Success, string? Error)> DeleteHhTokenAsync();
}
