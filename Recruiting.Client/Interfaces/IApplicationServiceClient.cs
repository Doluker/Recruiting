using Recruiting.Shared.DTOs;

namespace Recruiting.Client.Interfaces
{
    public interface IApplicationServiceClient
    {
        Task<PagedResult<ApplicationDTO>?> GetApplicationsAsync(ApplicationFilter filter);
        Task<ApplicationDTO?> GetByIdAsync(int id);
        Task<(bool Success, string? Error, int? Id)> CreateApplicationAsync(CreateApplicationRequest request);
        Task<(bool Success, string? Error)> DeleteApplicationAsync(int id);
    }
}
