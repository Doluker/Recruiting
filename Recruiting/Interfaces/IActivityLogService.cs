using Recruiting.Shared.DTOs;

namespace Recruiting.Interfaces;

public interface IActivityLogService
{
    Task LogAsync(string action, string? entity = null, int? entityId = null, string? details = null, int? userId = null, CancellationToken ct = default);
    Task<PagedResult<ActivityLogDTO>> GetLogsAsync(ActivityLogFilter filter, CancellationToken ct = default);
}
