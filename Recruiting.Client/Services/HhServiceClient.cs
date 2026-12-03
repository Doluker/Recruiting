using System.Net.Http.Json;
using Recruiting.Client.Interfaces;
using Recruiting.Shared.DTOs;

namespace Recruiting.Client.Services;

public class HhServiceClient : IHhServiceClient
{
    private readonly HttpClient _http;

    public HhServiceClient(HttpClient http)
    {
        _http = http;
    }

    public async Task<HhStatusDTO?> GetStatusAsync()
    {
        try
        {
            return await _http.GetFromJsonAsync<HhStatusDTO>("api/hh/status");
        }
        catch
        {
            return null;
        }
    }

    public async Task<(HhSyncResultDTO? Result, string? Error)> SyncAsync()
    {
        try
        {
            var resp = await _http.PostAsync("api/hh/sync", null);
            if (resp.IsSuccessStatusCode)
            {
                var result = await resp.Content.ReadFromJsonAsync<HhSyncResultDTO>();
                return (result, null);
            }
            var err = await resp.Content.ReadAsStringAsync();
            return (null, string.IsNullOrWhiteSpace(err) ? "Ошибка синхронизации с hh.ru" : err);
        }
        catch (Exception ex)
        {
            return (null, ex.Message);
        }
    }

    public async Task<HhPublicVacancySearchResult> SearchPublicVacanciesAsync(string query, int page = 1, int perPage = 10)
    {
        try
        {
            var url = $"api/hh/public-vacancies?query={Uri.EscapeDataString(query ?? string.Empty)}&page={page}&perPage={perPage}";
            return await _http.GetFromJsonAsync<HhPublicVacancySearchResult>(url)
                   ?? new HhPublicVacancySearchResult(new(), 0, page, 0);
        }
        catch (Exception ex)
        {
            return new HhPublicVacancySearchResult(new(), 0, page, 0, ex.Message);
        }
    }

    public async Task<(bool Success, string? Error, int? VacancyId)> ImportPublicVacancyAsync(string hhVacancyId)
    {
        try
        {
            var resp = await _http.PostAsync($"api/hh/public-vacancies/{Uri.EscapeDataString(hhVacancyId)}/import", null);
            if (resp.IsSuccessStatusCode)
            {
                var res = await resp.Content.ReadFromJsonAsync<OperationResult>();
                return (true, null, res?.EntityId);
            }
            var err = await resp.Content.ReadFromJsonAsync<ApiError>();
            return (false, err?.Message ?? "Не удалось импортировать вакансию", null);
        }
        catch (Exception ex)
        {
            return (false, ex.Message, null);
        }
    }

    public Task<(string? Url, string? Error)> GetOAuthUrlAsync() => FetchOAuthUrlAsync("api/hh/oauth/url");

    public Task<(string? Url, string? Error)> GetOAuthLoginUrlAsync() => FetchOAuthUrlAsync("api/hh/oauth/login-url");

    private async Task<(string? Url, string? Error)> FetchOAuthUrlAsync(string endpoint)
    {
        try
        {
            var resp = await _http.GetAsync(endpoint);
            if (resp.IsSuccessStatusCode)
            {
                var doc = await resp.Content.ReadFromJsonAsync<OAuthUrlResponse>();
                return (doc?.Url, null);
            }
            var err = await resp.Content.ReadFromJsonAsync<ApiError>();
            return (null, err?.Message ?? "Не удалось получить ссылку OAuth hh.ru");
        }
        catch (Exception ex)
        {
            return (null, ex.Message);
        }
    }

    private sealed record OAuthUrlResponse(string? Url);
}
