using System.Net.Http.Json;
using Recruiting.Client.Interfaces;
using Recruiting.Shared.DTOs;

namespace Recruiting.Client.Services;

public class LetterServiceClient : ILetterServiceClient
{
    private readonly HttpClient _http;

    public LetterServiceClient(HttpClient http)
    {
        _http = http;
    }

    public async Task<PagedResult<LetterDTO>?> GetLettersAsync(LetterFilter? filter = null)
    {
        filter ??= new LetterFilter(null, null, null);
        var query = $"api/letters?page={filter.Page}&pageSize={filter.PageSize}";
        if (filter.ApplicationId.HasValue) query += $"&applicationId={filter.ApplicationId.Value}";
        if (filter.StatusId.HasValue) query += $"&statusId={filter.StatusId.Value}";
        if (filter.KindId.HasValue) query += $"&kindId={filter.KindId.Value}";
        return await _http.GetFromJsonAsync<PagedResult<LetterDTO>>(query);
    }

    public async Task<(bool Success, string? Error, int? Id)> CreateLetterAsync(CreateLetterRequest request)
    {
        var response = await _http.PostAsJsonAsync("api/letters", request);
        if (response.IsSuccessStatusCode)
        {
            return (true, null, null);
        }
        var err = await response.Content.ReadFromJsonAsync<ApiError>();
        return (false, err?.Message ?? "Ошибка создания письма", null);
    }

    public async Task<(bool Success, string? Error)> SendLetterAsync(int id)
    {
        var response = await _http.PostAsync($"api/letters/{id}/send", null);
        if (response.IsSuccessStatusCode) return (true, null);
        var err = await response.Content.ReadFromJsonAsync<ApiError>();
        return (false, err?.Message ?? "Ошибка отправки письма");
    }

    public async Task<(bool Success, string? Error)> DeleteLetterAsync(int id)
    {
        var response = await _http.DeleteAsync($"api/letters/{id}");
        if (response.IsSuccessStatusCode) return (true, null);
        var err = await response.Content.ReadFromJsonAsync<ApiError>();
        return (false, err?.Message ?? "Ошибка удаления письма");
    }
}
