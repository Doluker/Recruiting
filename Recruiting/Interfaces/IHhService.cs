using Recruiting.Shared.DTOs;

namespace Recruiting.Interfaces;

public interface IHhService
{
    Task<HhStatusDTO> GetStatusAsync(CancellationToken ct = default);
    Task<HhSyncResultDTO> SyncAsync(CancellationToken ct = default);
    Task<HhPublicVacancySearchResult> SearchPublicVacanciesAsync(string query, int page = 1, int perPage = 10, CancellationToken ct = default);
    Task<(bool Success, string? Error, int? VacancyId)> ImportPublicVacancyAsync(string hhVacancyId, CancellationToken ct = default);
    (bool Success, string? Url, string? Error) GetOAuthAuthorizeUrl(bool isLoginFlow = false);
    Task<(bool Success, bool IsLoginFlow, string? RedirectPath, string? Error)> HandleOAuthCallbackAsync(string code, string state, CancellationToken ct = default);
}
