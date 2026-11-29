using Microsoft.EntityFrameworkCore;
using Recruiting.Interfaces;
using Recruiting.Models;
using Recruiting.Shared.DTOs;
using Recruiting.Shared.Enums;

namespace Recruiting.Services;

public class LetterService : ILetterService
{
    private readonly DataBaseContext _db;
    private readonly ICurrentUserService _currentUser;

    public LetterService(DataBaseContext db, ICurrentUserService currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    public async Task<PagedResult<LetterDTO>> GetLettersAsync(LetterFilter filter, CancellationToken ct = default)
    {
        var query = _db.Letters
            .AsNoTracking()
            .Include(l => l.Application).ThenInclude(a => a.Vacancy)
            .Include(l => l.Kind)
            .Include(l => l.Status)
            .AsQueryable();

        if (!_currentUser.IsAdmin)
        {
            var userId = _currentUser.UserId ?? 0;
            query = query.Where(l => l.Application.Vacancy.OwnerId == userId);
        }

        if (filter.ApplicationId.HasValue)
            query = query.Where(l => l.ApplicationId == filter.ApplicationId.Value);

        if (filter.StatusId.HasValue)
            query = query.Where(l => l.StatusId == filter.StatusId.Value);

        if (filter.KindId.HasValue)
            query = query.Where(l => l.KindId == filter.KindId.Value);

        var total = await query.CountAsync(ct);
        var page = filter.Page < 1 ? 1 : filter.Page;
        var pageSize = filter.PageSize < 1 ? 20 : filter.PageSize;

        var items = await query
            .OrderByDescending(l => l.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(l => new LetterDTO(
                l.Id,
                l.ApplicationId,
                l.KindId,
                l.Kind.Name,
                l.StatusId,
                l.Status.Name,
                l.Subject,
                l.Body,
                l.CreatedAt,
                l.SentAt))
            .ToListAsync(ct);

        return new PagedResult<LetterDTO>(items, total, page, pageSize);
    }

    public async Task<(bool Success, string? Error, int? Id)> CreateLetterAsync(CreateLetterRequest request, CancellationToken ct = default)
    {
        if (!_currentUser.UserId.HasValue)
            return (false, "Пользователь не авторизован", null);

        var app = await _db.Applications
            .Include(a => a.Vacancy)
            .FirstOrDefaultAsync(a => a.Id == request.ApplicationId, ct);

        if (app == null)
            return (false, "Отклик не найден", null);

        if (!_currentUser.IsAdmin && app.Vacancy.OwnerId != _currentUser.UserId)
            return (false, "Нет прав на отправку письма по этому отклику", null);

        var letter = new Letter
        {
            ApplicationId = request.ApplicationId,
            KindId = request.KindId,
            StatusId = (int)LetterStatusEnum.Queued,
            Subject = request.Subject.Trim(),
            Body = request.Body.Trim(),
            CreatedAt = DateTime.UtcNow
        };

        _db.Letters.Add(letter);
        await _db.SaveChangesAsync(ct);
        return (true, null, letter.Id);
    }

    public async Task<(bool Success, string? Error)> SendLetterAsync(int id, CancellationToken ct = default)
    {
        var letter = await _db.Letters
            .Include(l => l.Application).ThenInclude(a => a.Vacancy)
            .FirstOrDefaultAsync(l => l.Id == id, ct);

        if (letter == null)
            return (false, "Письмо не найдено");

        if (!_currentUser.IsAdmin && letter.Application.Vacancy.OwnerId != _currentUser.UserId)
            return (false, "Нет прав");

        letter.StatusId = (int)LetterStatusEnum.Sent;
        letter.SentAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return (true, null);
    }

    public async Task<(bool Success, string? Error)> DeleteLetterAsync(int id, CancellationToken ct = default)
    {
        var letter = await _db.Letters
            .Include(l => l.Application).ThenInclude(a => a.Vacancy)
            .FirstOrDefaultAsync(l => l.Id == id, ct);

        if (letter == null)
            return (false, "Письмо не найдено");

        if (!_currentUser.IsAdmin && letter.Application.Vacancy.OwnerId != _currentUser.UserId)
            return (false, "Нет прав");

        _db.Letters.Remove(letter);
        await _db.SaveChangesAsync(ct);
        return (true, null);
    }
}
