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
        return await _http.GetFromJsonAsync<UserSettingsDTO>("api/settings");
    }

    public async Task<(UserSettingsDTO? Data, string? Error)> UpdateSettingsAsync(UpdateUserSettingsRequest request)
    {
        var response = await _http.PutAsJsonAsync("api/settings", request);
        if (response.IsSuccessStatusCode)
        {
            var data = await response.Content.ReadFromJsonAsync<UserSettingsDTO>();
            return (data, null);
        }
        var err = await response.Content.ReadFromJsonAsync<ApiError>();
        return (null, err?.Message ?? "Ошибка сохранения настроек");
    }

    public async Task<(bool Success, string? Error)> DeleteHhTokenAsync()
    {
        var response = await _http.DeleteAsync("api/settings/hh-token");
        if (response.IsSuccessStatusCode) return (true, null);
        var err = await response.Content.ReadFromJsonAsync<ApiError>();
        return (false, err?.Message ?? "Ошибка удаления токена");
    }
}
