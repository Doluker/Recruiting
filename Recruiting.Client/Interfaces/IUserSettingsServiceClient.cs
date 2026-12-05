using Recruiting.Shared.DTOs;

namespace Recruiting.Client.Interfaces;

public interface IUserSettingsServiceClient
{
    Task<UserSettingsDTO?> GetSettingsAsync();
    Task<(bool Success, string? Error)> DeleteHhTokenAsync();
}
