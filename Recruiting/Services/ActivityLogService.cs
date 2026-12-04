using Microsoft.EntityFrameworkCore;
using Recruiting.Interfaces;
using Recruiting.Models;
using Recruiting.Shared.DTOs;

namespace Recruiting.Services;

public class ActivityLogService : IActivityLogService
{
    private readonly DataBaseContext _db;
    private readonly ICurrentUserService _currentUser;

    public ActivityLogService(DataBaseContext db, ICurrentUserService currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    public async Task LogAsync(string action, string? entity = null, int? entityId = null, string? details = null, int? userId = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(action);

        var effectiveUserId = userId ?? _currentUser.UserId;
        _db.ActivityLogs.Add(new ActivityLog
        {
            UserId = effectiveUserId,
            Action = action.Trim(),
            Entity = string.IsNullOrWhiteSpace(entity) ? null : entity.Trim(),
            EntityId = entityId,
            Details = string.IsNullOrWhiteSpace(details) ? null : details.Trim(),
            CreatedAt = DateTime.UtcNow
        });
        await _db.SaveChangesAsync(ct);
    }

    public async Task<PagedResult<ActivityLogDTO>> GetLogsAsync(ActivityLogFilter filter, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var query = _db.ActivityLogs
            .AsNoTracking()
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(filter.Action))
        {
            var actionFilter = filter.Action.Trim();
            query = query.Where(l => l.Action.Contains(actionFilter));
        }

        if (!string.IsNullOrWhiteSpace(filter.Entity))
        {
            var entityFilter = filter.Entity.Trim();
            query = query.Where(l => l.Entity == entityFilter);
        }

        if (filter.UserId.HasValue)
            query = query.Where(l => l.UserId == filter.UserId.Value);

        if (filter.From.HasValue)
        {
            var fromUtc = NormalizeUtc(filter.From.Value);
            query = query.Where(l => l.CreatedAt >= fromUtc);
        }

        if (filter.To.HasValue)
        {
            var toUtc = NormalizeUtc(filter.To.Value);
            query = query.Where(l => l.CreatedAt <= toUtc);
        }

        var total = await query.CountAsync(ct);
        var page = Math.Max(1, filter.Page);
        var pageSize = filter.PageSize < 1 ? 50 : Math.Min(filter.PageSize, 200);

        var items = await query
            .OrderByDescending(l => l.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(l => new ActivityLogDTO(
                l.Id,
                l.UserId,
                l.User != null ? l.User.UserName : "Система",
                l.Action,
                l.Entity,
                l.EntityId,
                l.Details,
                l.CreatedAt))
            .ToListAsync(ct);

        return new PagedResult<ActivityLogDTO>(items, total, page, pageSize);
    }

    private static DateTime NormalizeUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };
}
