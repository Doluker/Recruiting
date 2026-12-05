using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Recruiting.Interfaces;
using Recruiting.Models;
using Recruiting.Shared.DTOs;
using Recruiting.Shared.Enums;

namespace Recruiting.Services;

public class CandidateService : ICandidateService
{
    private readonly DataBaseContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly IStorageService _storage;

    public CandidateService(DataBaseContext db, ICurrentUserService currentUser, IStorageService storage)
    {
        _db = db;
        _currentUser = currentUser;
        _storage = storage;
    }

    public async Task<PagedResult<CandidateDTO>> GetCandidatesAsync(CandidateFilter filter)
    {
        var page = Math.Max(1, filter.Page);
        var pageSize = filter.PageSize < 1 ? 20 : Math.Min(filter.PageSize, 100);

        if (!_currentUser.IsAdmin && !_currentUser.UserId.HasValue)
            return new PagedResult<CandidateDTO>([], 0, page, pageSize);

        var query = _db.Candidates.AsNoTracking();

        // 1. Изоляция: HR видит своих кандидатов (или откликнувшихся на его вакансии)
        if (!_currentUser.IsAdmin)
        {
            var userId = _currentUser.UserId!.Value;
            query = query.Where(c => c.OwnerId == userId || c.Applications.Any(a => a.Vacancy.OwnerId == userId));
        }

        // 2. Поиск по ФИО, Email, телефону
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var s = filter.Search.Trim().ToLower();
            query = query.Where(c =>
                (c.Surname != null && c.Surname.ToLower().Contains(s)) ||
                (c.Name != null && c.Name.ToLower().Contains(s)) ||
                (c.Patronymic != null && c.Patronymic.ToLower().Contains(s)) ||
                (c.Email != null && c.Email.ToLower().Contains(s)) ||
                (c.Phone != null && c.Phone.Contains(s))
            );
        }

        // 3. Фильтры
        if (filter.CityId.HasValue)
            query = query.Where(c => c.CityId == filter.CityId.Value);

        if (filter.PositionId.HasValue)
            query = query.Where(c => c.PositionId == filter.PositionId.Value);

        if (filter.SourceId.HasValue)
            query = query.Where(c => c.SourceId == filter.SourceId.Value);

        if (filter.EducationId.HasValue)
            query = query.Where(c => c.EducationId == filter.EducationId.Value);

        if (filter.SkillId.HasValue)
            query = query.Where(c => c.CandidateSkills.Any(cs => cs.SkillId == filter.SkillId.Value));

        // 4. Подсчет общего количества
        var total = await query.CountAsync();

        // 5. Сортировка
        query = (filter.Sort?.ToLower(), filter.Direction) switch
        {
            ("name", SortDirectionEnum.Asc) => query.OrderBy(c => c.Surname).ThenBy(c => c.Name),
            ("name", SortDirectionEnum.Desc) => query.OrderByDescending(c => c.Surname).ThenByDescending(c => c.Name),
            ("experience", SortDirectionEnum.Asc) => query.OrderBy(c => c.ExperienceYears),
            ("experience", SortDirectionEnum.Desc) => query.OrderByDescending(c => c.ExperienceYears),
            (_, SortDirectionEnum.Asc) => query.OrderBy(c => c.CreatedAt),
            _ => query.OrderByDescending(c => c.CreatedAt)
        };

        // 6. Постраничность и проекция в SQL (без загрузки тяжелого ExtractedText из ResumeFiles)
        var items = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(c => new CandidateDTO(
                c.Id,
                c.OwnerId,
                c.Surname,
                c.Name,
                c.Patronymic,
                c.Email,
                c.Phone,
                c.CityId,
                c.City != null ? c.City.Name : null,
                c.PositionId,
                c.Position != null ? c.Position.Name : null,
                c.ExperienceYears,
                c.EducationId,
                c.Education != null ? c.Education.Name : null,
                c.SourceId,
                c.Source.Name,
                c.ExternalId,
                c.SourceUrl,
                c.CreatedAt,
                c.UpdatedAt,
                c.CandidateSkills.Select(cs => new CandidateSkillDTO(
                    cs.Id,
                    cs.SkillId,
                    cs.Skill != null ? cs.Skill.Name : string.Empty,
                    cs.Years
                )).ToList(),
                c.Applications.Count,
                c.ResumeFiles.Count,
                null,
                null,
                c.ResumeFiles
                    .OrderByDescending(r => r.UploadedAt)
                    .Select(r => (int?)r.Id)
                    .FirstOrDefault()
            ))
            .ToListAsync();

        return new PagedResult<CandidateDTO>(items, total, page, pageSize);
    }

    public async Task<CandidateDTO?> GetCandidateByIdAsync(int id)
    {
        if (!_currentUser.IsAdmin && !_currentUser.UserId.HasValue)
            return null;

        var candidate = await _db.Candidates
            .AsNoTracking()
            .AsSplitQuery()
            .Include(c => c.City)
            .Include(c => c.Position)
            .Include(c => c.Education)
            .Include(c => c.Source)
            .Include(c => c.CandidateSkills).ThenInclude(cs => cs.Skill)
            .Include(c => c.Applications).ThenInclude(a => a.Vacancy)
            .Include(c => c.ResumeFiles)
            .FirstOrDefaultAsync(c => c.Id == id);

        if (candidate == null)
            return null;

        if (!_currentUser.IsAdmin && candidate.OwnerId != _currentUser.UserId &&
            !candidate.Applications.Any(a => a.Vacancy.OwnerId == _currentUser.UserId))
        {
            return null;
        }

        var latestResume = candidate.ResumeFiles
            .OrderByDescending(r => r.UploadedAt)
            .FirstOrDefault();

        NlpResumeResponse? parsedProfile = null;
        if (!string.IsNullOrWhiteSpace(latestResume?.ParsedJsonKey))
        {
            try
            {
                await using var stream = await _storage.DownloadAsync(latestResume.ParsedJsonKey);
                parsedProfile = await JsonSerializer.DeserializeAsync<NlpResumeResponse>(stream);
            }
            catch { /* Если старый файл без JSON — просто игнорируем */ }
        }

        return MapToDto(candidate) with
        {
            ParsedProfile = parsedProfile,
            AnonymizedResumeText = latestResume?.ExtractedText,
            LatestResumeFileId = latestResume?.Id
        };
    }

    public async Task<(bool Success, string? Error)> DeleteCandidateAsync(int id)
    {
        if (!_currentUser.IsAdmin && !_currentUser.UserId.HasValue)
            return (false, "Пользователь не авторизован");

        var candidate = await _db.Candidates
            .Include(c => c.ResumeFiles)
            .FirstOrDefaultAsync(c => c.Id == id);

        if (candidate == null)
            return (false, "Кандидат не найден");

        if (!_currentUser.IsAdmin && candidate.OwnerId != _currentUser.UserId)
            return (false, "У вас нет прав на удаление этого кандидата");

        foreach (var file in candidate.ResumeFiles)
        {
            if (!string.IsNullOrWhiteSpace(file.ObjectKey))
            {
                try { await _storage.DeleteAsync(file.ObjectKey); }
                catch { /* Игнорируем ошибку удаления отсутствующего объекта в S3 */ }
            }

            if (!string.IsNullOrWhiteSpace(file.ParsedJsonKey))
            {
                try { await _storage.DeleteAsync(file.ParsedJsonKey); }
                catch { /* Игнорируем ошибку удаления отсутствующего объекта в S3 */ }
            }
        }

        if (candidate.ResumeFiles.Count > 0)
            _db.ResumeFiles.RemoveRange(candidate.ResumeFiles);

        _db.Candidates.Remove(candidate);
        await _db.SaveChangesAsync();
        return (true, null);
    }

    private static CandidateDTO MapToDto(Candidate c)
    {
        return new CandidateDTO(
            c.Id,
            c.OwnerId,
            c.Surname,
            c.Name,
            c.Patronymic,
            c.Email,
            c.Phone,
            c.CityId,
            c.City?.Name,
            c.PositionId,
            c.Position?.Name,
            c.ExperienceYears,
            c.EducationId,
            c.Education?.Name,
            c.SourceId,
            c.Source?.Name ?? "Неизвестно",
            c.ExternalId,
            c.SourceUrl,
            c.CreatedAt,
            c.UpdatedAt,
            c.CandidateSkills.Select(cs => new CandidateSkillDTO(
                cs.Id,
                cs.SkillId,
                cs.Skill?.Name ?? string.Empty,
                cs.Years
            )).ToList(),
            c.Applications?.Count ?? 0,
            c.ResumeFiles?.Count ?? 0,
            LatestResumeFileId: c.ResumeFiles?.OrderByDescending(r => r.UploadedAt).FirstOrDefault()?.Id
        );
    }
}
