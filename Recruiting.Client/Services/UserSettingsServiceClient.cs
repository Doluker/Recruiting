using System.Net.Http.Json;
using Recruiting.Client.Interfaces;
using Recruiting.Shared.DTOs;

namespace Recruiting.Client.Services;

public class UserSettingsServiceClient : IUserSettingsServiceClient
{
    private readonly HttpClient _http;

    public UserSettingsServiceClient(HttpClient http)
    {
        _http = http;
    }

    public async Task<UserSettingsDTO?> GetSettingsAsync()
    {
        try
        {
            return await _http.GetFromJsonAsync<UserSettingsDTO>("api/settings");
        }
        catch
        {
            return null;
        }
    }

    public async Task<(bool Success, string? Error)> DeleteHhTokenAsync()
    {
        try
        {
            var response = await _http.DeleteAsync("api/settings/hh-token");
            if (response.IsSuccessStatusCode) return (true, null);

            var err = await response.Content.ReadFromJsonAsync<ApiError>();
            return (false, err?.Message ?? "Ошибка удаления токена");
        }
        catch
        {
            return (false, "Ошибка удаления токена");
        }
    }
}
