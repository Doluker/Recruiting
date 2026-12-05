using Microsoft.EntityFrameworkCore;
using Recruiting.Interfaces;
using Recruiting.Models;
using Recruiting.Shared.DTOs;
using Recruiting.Shared.Helpers;

namespace Recruiting.Services
{
    public class ApplicationService : IApplicationService
    {
        private const int MaxPageSize = 100;

        private readonly DataBaseContext _db;
        private readonly ICurrentUserService _currentUser;
        private readonly IActivityLogService _activityLog;

        public ApplicationService(DataBaseContext db, ICurrentUserService currentUser, IActivityLogService activityLog)
        {
            _db = db;
            _currentUser = currentUser;
            _activityLog = activityLog;
        }

        public async Task<PagedResult<ApplicationDTO>> GetApplicationsAsync(ApplicationFilter filter)
        {
            var page = filter.Page < 1 ? 1 : filter.Page;
            var pageSize = Math.Clamp(filter.PageSize < 1 ? 20 : filter.PageSize, 1, MaxPageSize);

            if (!_currentUser.IsAdmin && !_currentUser.UserId.HasValue)
                return new PagedResult<ApplicationDTO>(new List<ApplicationDTO>(), 0, page, pageSize);

            var query = _db.Applications
                .AsNoTracking()
                .Include(a => a.Vacancy)
                .Include(a => a.Candidate)
                .AsQueryable();

            // Изоляция: HR видит отклики по своим вакансиям
            if (!_currentUser.IsAdmin)
            {
                var userId = _currentUser.UserId!.Value;
                query = query.Where(a => a.Vacancy.OwnerId == userId);
            }

            if (filter.VacancyId.HasValue)
                query = query.Where(a => a.VacancyId == filter.VacancyId.Value);

            if (filter.CandidateId.HasValue)
                query = query.Where(a => a.CandidateId == filter.CandidateId.Value);

            var total = await query.CountAsync();

            var entities = await query
                .OrderByDescending(a => a.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            var items = entities.Select(MapToDto).ToList();
            return new PagedResult<ApplicationDTO>(items, total, page, pageSize);
        }

        public async Task<ApplicationDTO?> GetApplicationByIdAsync(int id)
        {
            if (!_currentUser.IsAdmin && !_currentUser.UserId.HasValue)
                return null;

            var app = await _db.Applications
                .AsNoTracking()
                .Include(a => a.Vacancy)
                .Include(a => a.Candidate)
                .FirstOrDefaultAsync(a => a.Id == id);

            if (app == null)
                return null;

            if (!_currentUser.IsAdmin && app.Vacancy.OwnerId != _currentUser.UserId)
                return null;

            return MapToDto(app);
        }

        public async Task<(bool Success, string? Error, int? Id)> CreateApplicationAsync(CreateApplicationRequest request)
        {
            if (!_currentUser.UserId.HasValue)
                return (false, "Пользователь не авторизован", null);

            var vacancy = await _db.Vacancies
                .AsNoTracking()
                .Include(v => v.VacancySkills)
                    .ThenInclude(vs => vs.Skill)
                .FirstOrDefaultAsync(v => v.Id == request.VacancyId);

            if (vacancy == null)
                return (false, "Вакансия не найдена", null);

            if (!_currentUser.IsAdmin && vacancy.OwnerId != _currentUser.UserId)
                return (false, "У вас нет прав на добавление отклика к этой вакансии", null);

            var candidate = await _db.Candidates
                .AsNoTracking()
                .Include(c => c.CandidateSkills)
                    .ThenInclude(cs => cs.Skill)
                .FirstOrDefaultAsync(c => c.Id == request.CandidateId);

            if (candidate == null)
                return (false, "Кандидат не найден", null);

            if (!_currentUser.IsAdmin && candidate.OwnerId != _currentUser.UserId)
                return (false, "У вас нет прав на использование этого кандидата", null);

            var alreadyApplied = await _db.Applications.AnyAsync(a =>
                a.VacancyId == request.VacancyId && a.CandidateId == request.CandidateId);

            if (alreadyApplied)
                return (false, "Этот кандидат уже привязан к данной вакансии", null);

            var scoreResult = MatchScoringHelper.Calculate(
                vacancy.VacancySkills.Select(vs => (vs.Skill.Name, vs.IsRequired)),
                vacancy.ExperienceYears,
                vacancy.EducationId,
                candidate.CandidateSkills.Select(cs => cs.Skill.Name),
                candidate.ExperienceYears,
                candidate.EducationId);

            var now = DateTime.UtcNow;
            var app = new Application
            {
                VacancyId = request.VacancyId,
                CandidateId = request.CandidateId,
                Score = scoreResult.TotalScore,
                SkillsScore = scoreResult.SkillsScore,
                ExperienceScore = scoreResult.ExperienceScore,
                EducationScore = scoreResult.EducationScore,
                CreatedAt = now,
                UpdatedAt = now
            };

            _db.Applications.Add(app);
            await _db.SaveChangesAsync();
            await _activityLog.LogAsync("Создание отклика", "Application", app.Id);

            return (true, null, app.Id);
        }

        public async Task<(bool Success, string? Error)> DeleteApplicationAsync(int id)
        {
            if (!_currentUser.IsAdmin && !_currentUser.UserId.HasValue)
                return (false, "Пользователь не авторизован");

            var app = await _db.Applications
                .Include(a => a.Vacancy)
                .FirstOrDefaultAsync(a => a.Id == id);

            if (app == null)
                return (false, "Отклик не найден");

            if (!_currentUser.IsAdmin && app.Vacancy.OwnerId != _currentUser.UserId)
                return (false, "У вас нет прав на удаление этого отклика");

            _db.Applications.Remove(app);
            await _db.SaveChangesAsync();
            await _activityLog.LogAsync("Удаление отклика", "Application", app.Id);

            return (true, null);
        }

        private static ApplicationDTO MapToDto(Application a)
        {
            var candidateFullName = string.Join(" ", new[] { a.Candidate?.Surname, a.Candidate?.Name, a.Candidate?.Patronymic }
                .Where(s => !string.IsNullOrWhiteSpace(s)));

            if (string.IsNullOrWhiteSpace(candidateFullName))
                candidateFullName = a.Candidate?.Email ?? $"Кандидат #{a.CandidateId}";

            return new ApplicationDTO(
                a.Id,
                a.VacancyId,
                a.Vacancy?.Title ?? string.Empty,
                a.CandidateId,
                candidateFullName,
                a.Score,
                a.SkillsScore,
                a.ExperienceScore,
                a.EducationScore,
                a.CreatedAt,
                a.UpdatedAt
            );
        }
    }
}
