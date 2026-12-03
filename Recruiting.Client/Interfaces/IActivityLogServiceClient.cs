using Recruiting.Shared.DTOs;

namespace Recruiting.Client.Interfaces;

public interface IActivityLogServiceClient
{
    Task<PagedResult<ActivityLogDTO>?> GetLogsAsync(int page = 1, int pageSize = 50);
    Task LogContactAsync(string channel, int candidateId, string? details = null);
}
