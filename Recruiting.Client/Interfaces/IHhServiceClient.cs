using Recruiting.Shared.DTOs;

namespace Recruiting.Client.Interfaces;

public interface IHhServiceClient
{
    Task<HhStatusDTO?> GetStatusAsync();
    Task<(HhSyncResultDTO? Result, string? Error)> SyncAsync();
    Task<HhPublicVacancySearchResult> SearchPublicVacanciesAsync(string query, int page = 1, int perPage = 10);
    Task<(bool Success, string? Error, int? VacancyId)> ImportPublicVacancyAsync(string hhVacancyId);
    Task<(string? Url, string? Error)> GetOAuthUrlAsync();
    Task<(string? Url, string? Error)> GetOAuthLoginUrlAsync();
}
