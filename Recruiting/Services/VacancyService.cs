using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Recruiting.Interfaces;
using Recruiting.Models;
using Recruiting.Shared.DTOs;
using Recruiting.Shared.Helpers;
using Recruiting.Shared.Helpers;
using Recruiting.Shared.Enums;

namespace Recruiting.Services
{
    public class VacancyService : IVacancyService
    {
        private const int MaxPageSize = 100;
        private const int MaxTitleLength = 200;

        private readonly DataBaseContext _db;
        private readonly ICurrentUserService _currentUser;
        private readonly IActivityLogService _activityLog;

        public VacancyService(DataBaseContext db, ICurrentUserService currentUser, IActivityLogService activityLog)
        {
            _db = db;
            _currentUser = currentUser;
            _activityLog = activityLog;
        }

        public async Task<PagedResult<VacancyDTO>> GetVacanciesAsync(VacancyFilter filter, CancellationToken ct = default)
        {
            var page = filter.Page < 1 ? 1 : filter.Page;
            var pageSize = filter.PageSize < 1 ? 20 : Math.Min(filter.PageSize, MaxPageSize);

            var query = _db.Vacancies.AsNoTracking().AsQueryable();

            // Изоляция данных: HR видит только свои, Admin — все
            if (!_currentUser.IsAdmin)
            {
                if (_currentUser.UserId is not int currentUserId)
                    return new PagedResult<VacancyDTO>([], 0, page, pageSize);

                query = query.Where(v => v.OwnerId == currentUserId);
            }

            // Фильтрация
            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var search = filter.Search.Trim().ToLower();
                query = query.Where(v => v.Title.ToLower().Contains(search) ||
                                         (v.Description != null && v.Description.ToLower().Contains(search)));
            }

            if (filter.StatusId.HasValue)
                query = query.Where(v => v.VacancyStatusId == filter.StatusId.Value);

            if (filter.CityId.HasValue)
                query = query.Where(v => v.CityId == filter.CityId.Value);

            if (filter.SourceId.HasValue)
                query = query.Where(v => v.SourceId == filter.SourceId.Value);

            if (filter.OnlyActive == true)
                query = query.Where(v => v.VacancyStatusId == (int)VacancyStatusEnum.Active);

            var total = await query.CountAsync(ct);

            // Сортировка (при сортировке по зарплате вакансии с указанной зарплатой идут первыми)
            query = (filter.Sort?.Trim().ToLowerInvariant(), filter.Direction) switch
            {
                ("title", SortDirectionEnum.Asc) => query.OrderBy(v => v.Title),
                ("title", SortDirectionEnum.Desc) => query.OrderByDescending(v => v.Title),
                ("salary", SortDirectionEnum.Asc) => query
                    .OrderBy(v => !(v.SalaryFrom ?? v.SalaryTo).HasValue)
                    .ThenBy(v => v.SalaryFrom ?? v.SalaryTo),
                ("salary", SortDirectionEnum.Desc) => query
                    .OrderByDescending(v => (v.SalaryTo ?? v.SalaryFrom).HasValue)
                    .ThenByDescending(v => v.SalaryTo ?? v.SalaryFrom),
                (_, SortDirectionEnum.Asc) => query.OrderBy(v => v.CreatedAt),
                _ => query.OrderByDescending(v => v.CreatedAt)
            };

            var items = await query
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(VacancyDtoProjection)
                .ToListAsync(ct);

            return new PagedResult<VacancyDTO>(items, total, page, pageSize);
        }

        public async Task<VacancyDTO?> GetVacancyByIdAsync(int id, CancellationToken ct = default)
        {
            var query = _db.Vacancies
                .AsNoTracking()
                .Where(v => v.Id == id);

            if (!_currentUser.IsAdmin)
            {
                if (_currentUser.UserId is not int currentUserId)
                    return null;

                query = query.Where(v => v.OwnerId == currentUserId);
            }

            return await query
                .Select(VacancyDtoProjection)
                .FirstOrDefaultAsync(ct);
        }

        public async Task<(bool Success, string? Error, int? Id)> CreateVacancyAsync(CreateVacancyRequest request, CancellationToken ct = default)
        {
            if (!_currentUser.UserId.HasValue)
                return (false, "Пользователь не авторизован", null);

            var statusId = request.VacancyStatusId > 0 ? request.VacancyStatusId : (int)VacancyStatusEnum.Draft;
            var sourceId = request.SourceId > 0 ? request.SourceId : (int)SourceEnum.Manual;

            var validationError = await ValidateVacancyAsync(
                request.Title,
                statusId,
                sourceId,
                request.CityId,
                request.EducationId,
                request.SalaryFrom,
                request.SalaryTo,
                request.ExperienceYears,
                request.Skills,
                ct);

            if (validationError != null)
                return (false, validationError, null);

            var now = DateTime.UtcNow;
            var vacancy = new Vacancy
            {
                OwnerId = _currentUser.UserId.Value,
                Title = request.Title.Trim(),
                Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
                VacancyStatusId = statusId,
                CityId = request.CityId,
                SourceId = sourceId,
                SalaryFrom = request.SalaryFrom,
                SalaryTo = request.SalaryTo,
                ExperienceYears = request.ExperienceYears,
                EducationId = request.EducationId,
                CreatedAt = now,
                UpdatedAt = now
            };

            AddUniqueSkills(vacancy, request.Skills);

            await RecalculateApplicationsScoreAsync(vacancy, ct);

            _db.Vacancies.Add(vacancy);
            await _db.SaveChangesAsync(ct);
            await _activityLog.LogAsync("Создание вакансии", "Vacancy", vacancy.Id, vacancy.Title);

            return (true, null, vacancy.Id);
        }

        public async Task<(bool Success, string? Error)> UpdateVacancyAsync(int id, UpdateVacancyRequest request, CancellationToken ct = default)
        {
            var vacancy = await _db.Vacancies
                .Include(v => v.VacancySkills)
                .FirstOrDefaultAsync(v => v.Id == id, ct);

            if (vacancy == null)
                return (false, "Вакансия не найдена");

            if (!_currentUser.IsAdmin && vacancy.OwnerId != _currentUser.UserId)
                return (false, "У вас нет прав на редактирование этой вакансии");

            var validationError = await ValidateVacancyAsync(
                request.Title,
                request.VacancyStatusId,
                request.SourceId,
                request.CityId,
                request.EducationId,
                request.SalaryFrom,
                request.SalaryTo,
                request.ExperienceYears,
                request.Skills,
                ct);

            if (validationError != null)
                return (false, validationError);

            vacancy.Title = request.Title.Trim();
            vacancy.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
            vacancy.VacancyStatusId = request.VacancyStatusId;
            vacancy.CityId = request.CityId;
            vacancy.SourceId = request.SourceId;
            vacancy.SalaryFrom = request.SalaryFrom;
            vacancy.SalaryTo = request.SalaryTo;
            vacancy.ExperienceYears = request.ExperienceYears;
            vacancy.EducationId = request.EducationId;
            vacancy.UpdatedAt = DateTime.UtcNow;

            vacancy.VacancySkills.Clear();
            AddUniqueSkills(vacancy, request.Skills);

            await RecalculateApplicationsScoreAsync(vacancy, ct);

            await RecalculateApplicationsScoreAsync(vacancy, ct);

            await _db.SaveChangesAsync(ct);
            return (true, null);
        }

        public async Task<(bool Success, string? Error)> DeleteAsync(int id, CancellationToken ct = default)
        {
            var vacancy = await _db.Vacancies.FindAsync([id], ct);
            if (vacancy == null)
                return (false, "Вакансия не найдена");

            if (!_currentUser.IsAdmin && vacancy.OwnerId != _currentUser.UserId)
                return (false, "У вас нет прав на удаление этой вакансии");

            _db.Vacancies.Remove(vacancy);
            await _db.SaveChangesAsync(ct);
            return (true, null);
        }

        private async Task<string?> ValidateVacancyAsync(
            string title,
            int statusId,
            int sourceId,
            int? cityId,
            int? educationId,
            int? salaryFrom,
            int? salaryTo,
            int? experienceYears,
            List<VacancySkillRequest>? skills,
            CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(title))
                return "Название вакансии обязательно для заполнения";

            if (title.Trim().Length > MaxTitleLength)
                return $"Название вакансии не должно превышать {MaxTitleLength} символов";

            if (salaryFrom < 0 || salaryTo < 0)
                return "Зарплата не может быть отрицательной";

            if (salaryFrom.HasValue && salaryTo.HasValue && salaryFrom > salaryTo)
                return "Минимальная зарплата не может превышать максимальную";

            if (experienceYears < 0)
                return "Опыт работы не может быть отрицательным";

            if (!await _db.VacancyStatuses.AnyAsync(s => s.Id == statusId, ct))
                return "Указанный статус вакансии не существует";

            if (!await _db.Sources.AnyAsync(s => s.Id == sourceId, ct))
                return "Указанный источник не существует";

            if (cityId.HasValue && !await _db.Cities.AnyAsync(c => c.Id == cityId.Value, ct))
                return "Указанный город не существует";

            if (educationId.HasValue && !await _db.Educations.AnyAsync(e => e.Id == educationId.Value, ct))
                return "Указанный уровень образования не существует";

            if (skills is { Count: > 0 })
            {
                var requestedSkillIds = skills.Select(s => s.SkillId).Distinct().ToList();
                var existingCount = await _db.Skills.CountAsync(s => requestedSkillIds.Contains(s.Id), ct);
                if (existingCount != requestedSkillIds.Count)
                    return "Один или несколько указанных навыков не существуют";
            }

            return null;
        }

        private async Task RecalculateApplicationsScoreAsync(Vacancy vacancy, CancellationToken ct)
        {
            var applications = await _db.Applications
                .Include(a => a.Candidate)
                    .ThenInclude(c => c.CandidateSkills)
                        .ThenInclude(cs => cs.Skill)
                .Where(a => a.VacancyId == vacancy.Id)
                .ToListAsync(ct);

            if (applications.Count == 0)
                return;

            var skillIds = vacancy.VacancySkills.Select(vs => vs.SkillId).Distinct().ToList();
            var skillNamesById = skillIds.Count > 0
                ? await _db.Skills
                    .Where(s => skillIds.Contains(s.Id))
                    .ToDictionaryAsync(s => s.Id, s => s.Name, ct)
                : new Dictionary<int, string>();

            var vacancySkills = vacancy.VacancySkills
                .Where(vs => skillNamesById.ContainsKey(vs.SkillId))
                .Select(vs => (skillNamesById[vs.SkillId], vs.IsRequired))
                .ToList();

            var now = DateTime.UtcNow;
            foreach (var app in applications)
            {
                var scoreResult = MatchScoringHelper.Calculate(
                    vacancySkills,
                    vacancy.ExperienceYears,
                    vacancy.EducationId,
                    app.Candidate.CandidateSkills.Select(cs => cs.Skill.Name),
                    app.Candidate.ExperienceYears,
                    app.Candidate.EducationId);

                app.Score = scoreResult.TotalScore;
                app.SkillsScore = scoreResult.SkillsScore;
                app.ExperienceScore = scoreResult.ExperienceScore;
                app.EducationScore = scoreResult.EducationScore;
                app.UpdatedAt = now;
            }
        }

        private static void AddUniqueSkills(Vacancy vacancy, List<VacancySkillRequest>? skills)
        {
            if (skills is not { Count: > 0 })
                return;

            foreach (var group in skills.GroupBy(s => s.SkillId))
            {
                vacancy.VacancySkills.Add(new VacancySkill
                {
                    SkillId = group.Key,
                    IsRequired = group.Any(x => x.IsRequired)
                });
            }
        }

        private static readonly Expression<Func<Vacancy, VacancyDTO>> VacancyDtoProjection = v => new VacancyDTO(
            v.Id,
            v.Title,
            v.Description,
            v.VacancyStatusId,
            v.VacancyStatus != null ? v.VacancyStatus.Name : string.Empty,
            v.CityId,
            v.City != null ? v.City.Name : null,
            v.SourceId,
            v.Source != null ? v.Source.Name : string.Empty,
            v.SalaryFrom,
            v.SalaryTo,
            v.ExperienceYears,
            v.EducationId,
            v.Education != null ? v.Education.Name : null,
            v.OwnerId,
            v.CreatedAt,
            v.UpdatedAt,
            v.VacancySkills.Select(vs => new VacancySkillDTO(
                vs.Id,
                vs.SkillId,
                vs.Skill != null ? vs.Skill.Name : string.Empty,
                vs.IsRequired
            )).ToList(),
            v.Applications.Count
        );
    }
}
