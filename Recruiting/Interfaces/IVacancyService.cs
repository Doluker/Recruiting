using Recruiting.Shared.DTOs;

namespace Recruiting.Interfaces
{
    public interface IVacancyService
    {
        Task<PagedResult<VacancyDTO>> GetVacanciesAsync(VacancyFilter filter, CancellationToken ct = default);
        Task<VacancyDTO?> GetVacancyByIdAsync(int id, CancellationToken ct = default);
        Task<(bool Success, string? Error, int? Id)> CreateVacancyAsync(CreateVacancyRequest request, CancellationToken ct = default);
        Task<(bool Success, string? Error)> UpdateVacancyAsync(int id, UpdateVacancyRequest request, CancellationToken ct = default);
        Task<(bool Success, string? Error)> ChangeStatusAsync(int id, int statusId, CancellationToken ct = default);
        Task<(bool Success, string? Error)> DeleteAsync(int id, CancellationToken ct = default);
    }
}
