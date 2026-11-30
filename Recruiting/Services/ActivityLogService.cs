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
        var effectiveUserId = userId ?? _currentUser.UserId;
        _db.ActivityLogs.Add(new ActivityLog
        {
            UserId = effectiveUserId,
            Action = action,
            Entity = entity,
            EntityId = entityId,
            Details = details,
            CreatedAt = DateTime.UtcNow
        });
        await _db.SaveChangesAsync(ct);
    }

    public async Task<PagedResult<ActivityLogDTO>> GetLogsAsync(ActivityLogFilter filter, CancellationToken ct = default)
    {
        var query = _db.ActivityLogs
            .AsNoTracking()
            .Include(l => l.User)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(filter.Action))
            query = query.Where(l => l.Action.Contains(filter.Action));

        if (!string.IsNullOrWhiteSpace(filter.Entity))
            query = query.Where(l => l.Entity == filter.Entity);

        if (filter.UserId.HasValue)
            query = query.Where(l => l.UserId == filter.UserId.Value);

        var total = await query.CountAsync(ct);
        var page = filter.Page < 1 ? 1 : filter.Page;
        var pageSize = filter.PageSize < 1 ? 50 : filter.PageSize;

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
}
