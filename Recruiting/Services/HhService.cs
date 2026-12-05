using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Recruiting.Options;
using Recruiting.Interfaces;
using Recruiting.Models;
using Recruiting.Shared.DTOs;
using Recruiting.Shared.Enums;
using Recruiting.Shared.Helpers;

namespace Recruiting.Services;

public class HhService : IHhService
{
    private readonly HttpClient _http;
    private readonly DataBaseContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly IUserSettingsService _userSettings;
    private readonly IActivityLogService _activityLog;
    private readonly ILogger<HhService> _logger;
    private readonly HhOptions _hhOptions;
    private readonly IDataProtector _stateProtector;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private string? _lastAppTokenError;
    private static string? _cachedAppToken;
    private static DateTime _appTokenExpiresAt;
    private static readonly SemaphoreSlim _appTokenLock = new(1, 1);

    public HhService(
        HttpClient http,
        DataBaseContext db,
        ICurrentUserService currentUser,
        IUserSettingsService userSettings,
        IActivityLogService activityLog,
        ILogger<HhService> logger,
        IOptions<HhOptions> hhOptions,
        IDataProtectionProvider dataProtectionProvider,
        IHttpContextAccessor httpContextAccessor)
    {
        _http = http;
        _db = db;
        _currentUser = currentUser;
        _userSettings = userSettings;
        _activityLog = activityLog;
        _logger = logger;
        _hhOptions = hhOptions.Value;
        _stateProtector = dataProtectionProvider.CreateProtector("RecruitFlow.HhOAuth.State.v1");
        _httpContextAccessor = httpContextAccessor;
    }

    public async Task<HhStatusDTO> GetStatusAsync(CancellationToken ct = default)
    {
        var userId = _currentUser.UserId ?? throw new UnauthorizedAccessException();
        var token = await TryGetDecryptedTokenAsync(userId, ct);

        if (string.IsNullOrWhiteSpace(token))
        {
            return new HhStatusDTO(false, false, null, null, null, "Токен hh.ru не задан — доступен публичный поиск вакансий.");
        }

        try
        {
            using var doc = await SendGetAsync("me", token, ct);
            if (doc == null)
            {
                return new HhStatusDTO(true, false, null, null, null, "Токен hh.ru недействителен или истёк.");
            }

            var root = doc.RootElement;
            var firstName = root.TryGetProperty("first_name", out var fn) ? fn.GetString() : null;
            var lastName = root.TryGetProperty("last_name", out var ln) ? ln.GetString() : null;
            var accountName = string.Join(" ", new[] { lastName, firstName }.Where(s => !string.IsNullOrWhiteSpace(s)));

            string? employerId = null;
            string? employerName = null;
            if (root.TryGetProperty("employer", out var emp) && emp.ValueKind == JsonValueKind.Object)
            {
                employerId = emp.TryGetProperty("id", out var eid) ? eid.GetString() : null;
                employerName = emp.TryGetProperty("name", out var ename) ? ename.GetString() : null;
            }

            return new HhStatusDTO(
                HasToken: true,
                IsValid: true,
                AccountName: string.IsNullOrWhiteSpace(accountName) ? null : accountName,
                EmployerName: employerName,
                EmployerId: employerId);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Ошибка проверки токена hh.ru для пользователя #{UserId}", userId);
            return new HhStatusDTO(true, false, null, null, null, $"Ошибка связи с hh.ru: {ex.Message}");
        }
    }

    public async Task<HhPublicVacancySearchResult> SearchPublicVacanciesAsync(string query, int page = 1, int perPage = 10, CancellationToken ct = default)
    {
        var userId = _currentUser.UserId;
        var userToken = userId.HasValue ? await TryGetDecryptedTokenAsync(userId.Value, ct) : null;
        var token = !string.IsNullOrWhiteSpace(userToken) ? userToken : await GetAppTokenAsync(ct);
        var q = string.IsNullOrWhiteSpace(query) ? "Разработчик" : query.Trim();
        var safePerPage = Math.Clamp(perPage, 1, 50);
        var hhPage = Math.Max(0, page - 1);
        var url = $"vacancies?text={Uri.EscapeDataString(q)}&search_field=name&page={hhPage}&per_page={safePerPage}";

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            if (!string.IsNullOrWhiteSpace(token))
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var resp = await _http.SendAsync(req, ct);
            if (resp.StatusCode == HttpStatusCode.Forbidden && !string.IsNullOrWhiteSpace(userToken))
            {
                var appToken = await GetAppTokenAsync(ct);
                if (!string.IsNullOrWhiteSpace(appToken) && appToken != token)
                {
                    using var retryReq = new HttpRequestMessage(HttpMethod.Get, url);
                    retryReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", appToken);
                    using var retryResp = await _http.SendAsync(retryReq, ct);
                    if (retryResp.IsSuccessStatusCode)
                    {
                        return await ParsePublicVacancySearchResponseAsync(retryResp, page, ct);
                    }
                    var retryErr = await retryResp.Content.ReadAsStringAsync(ct);
                    _logger.LogWarning("hh.ru app-token retry returned {StatusCode}: {Body}", (int)retryResp.StatusCode, retryErr);
                    return new HhPublicVacancySearchResult(new(), 0, page, 0, $"hh.ru (app-token) вернул {(int)retryResp.StatusCode}: {retryErr}");
                }
            }
            if (!resp.IsSuccessStatusCode)
            {
                var errBody = await resp.Content.ReadAsStringAsync(ct);
                _logger.LogWarning("hh.ru public search returned {StatusCode}: {Body}", (int)resp.StatusCode, errBody);
                var msg = $"hh.ru вернул {(int)resp.StatusCode}: {errBody}" + (string.IsNullOrWhiteSpace(_lastAppTokenError) ? "" : $" | appToken: {_lastAppTokenError}");
                return new HhPublicVacancySearchResult(new(), 0, page, 0, msg);
            }

            return await ParsePublicVacancySearchResponseAsync(resp, page, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Ошибка публичного поиска вакансий на hh.ru");
            return new HhPublicVacancySearchResult(new(), 0, page, 0, $"Ошибка запроса к hh.ru: {ex.Message}");
        }
    }

    private static async Task<HhPublicVacancySearchResult> ParsePublicVacancySearchResponseAsync(HttpResponseMessage resp, int page, CancellationToken ct)
    {
        await using var stream = await resp.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            var root = doc.RootElement;

            var found = root.TryGetProperty("found", out var fEl) && fEl.ValueKind == JsonValueKind.Number ? fEl.GetInt32() : 0;
            var pages = root.TryGetProperty("pages", out var pEl) && pEl.ValueKind == JsonValueKind.Number ? pEl.GetInt32() : 0;

            var result = new List<HhPublicVacancyDTO>();
            if (root.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in items.EnumerateArray())
                {
                    var id = item.TryGetProperty("id", out var idEl) ? idEl.GetString() : null;
                    var title = item.TryGetProperty("name", out var nameEl) ? nameEl.GetString() : null;
                    if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(title)) continue;

                    string? company = null;
                    if (item.TryGetProperty("employer", out var emp) && emp.ValueKind == JsonValueKind.Object)
                        company = emp.TryGetProperty("name", out var cn) ? cn.GetString() : null;

                    string? city = null;
                    if (item.TryGetProperty("area", out var area) && area.ValueKind == JsonValueKind.Object)
                        city = area.TryGetProperty("name", out var an) ? an.GetString() : null;

                    int? salFrom = null, salTo = null;
                    string? currency = null;
                    if (item.TryGetProperty("salary", out var sal) && sal.ValueKind == JsonValueKind.Object)
                    {
                        if (sal.TryGetProperty("from", out var sf) && sf.ValueKind == JsonValueKind.Number) salFrom = sf.GetInt32();
                        if (sal.TryGetProperty("to", out var st) && st.ValueKind == JsonValueKind.Number) salTo = st.GetInt32();
                        if (sal.TryGetProperty("currency", out var cur) && cur.ValueKind == JsonValueKind.String) currency = cur.GetString();
                    }

                    string? expName = null;
                    if (item.TryGetProperty("experience", out var exp) && exp.ValueKind == JsonValueKind.Object)
                        expName = exp.TryGetProperty("name", out var en) ? en.GetString() : null;

                    var altUrl = item.TryGetProperty("alternate_url", out var urlEl) ? urlEl.GetString() ?? string.Empty : string.Empty;

                    result.Add(new HhPublicVacancyDTO(id, title, company, city, salFrom, salTo, currency, expName, altUrl, new List<string>()));
                }
            }

            return new HhPublicVacancySearchResult(result, found, page, pages);
    }
    public async Task<(bool Success, string? Error, int? VacancyId)> ImportPublicVacancyAsync(string hhVacancyId, CancellationToken ct = default)
    {
        var userId = _currentUser.UserId ?? throw new UnauthorizedAccessException();
        if (string.IsNullOrWhiteSpace(hhVacancyId))
            return (false, "Не указан идентификатор вакансии hh.ru", null);

        var userToken = await TryGetDecryptedTokenAsync(userId, ct);
        var vacPath = $"vacancies/{Uri.EscapeDataString(hhVacancyId.Trim())}";
        using var vacDoc = (!string.IsNullOrWhiteSpace(userToken) ? await SendGetAsync(vacPath, userToken, ct) : null)
            ?? await SendGetAsync(vacPath, await GetAppTokenAsync(ct), ct);
        if (vacDoc == null)
            return (false, "Не удалось получить вакансию с публичного API hh.ru", null);

        var (vacancy, created) = await UpsertVacancyFromJsonAsync(userId, hhVacancyId.Trim(), vacDoc.RootElement, ct);
        await _activityLog.LogAsync(
            created ? "Импорт вакансии с hh.ru" : "Обновление вакансии с hh.ru",
            "Vacancy",
            vacancy.Id,
            vacancy.Title,
            userId,
            ct);

        return (true, null, vacancy.Id);
    }

    public async Task<HhSyncResultDTO> SyncAsync(CancellationToken ct = default)
    {
        var userId = _currentUser.UserId ?? throw new UnauthorizedAccessException();
        var token = await TryGetDecryptedTokenAsync(userId, ct);

        if (string.IsNullOrWhiteSpace(token))
        {
            return new HhSyncResultDTO(0, 0, 0, 0, "Токен работодателя не задан. Используйте кнопку «Найти на hh.ru» для импорта публичных вакансий.");
        }

        var status = await GetStatusAsync(ct);
        if (!status.IsValid)
        {
            return new HhSyncResultDTO(0, 0, 0, 0, status.Error ?? "Не удалось авторизоваться в hh.ru.");
        }

        if (string.IsNullOrWhiteSpace(status.EmployerId))
        {
            return new HhSyncResultDTO(0, 0, 0, 0, "Аккаунт hh.ru не является аккаунтом работодателя (нет employer.id).");
        }

        int vacanciesImported = 0;
        int vacanciesUpdated = 0;
        int candidatesImported = 0;
        int applicationsCreated = 0;

        using var vacListDoc = await SendGetAsync($"employers/{status.EmployerId}/vacancies/active?per_page=50", token, ct);
        if (vacListDoc == null || !vacListDoc.RootElement.TryGetProperty("items", out var vacItems) || vacItems.ValueKind != JsonValueKind.Array)
        {
            return new HhSyncResultDTO(0, 0, 0, 0, "Не удалось получить список активных вакансий с hh.ru.");
        }

        var now = DateTime.UtcNow;

        foreach (var vacSummary in vacItems.EnumerateArray())
        {
            var hhVacId = vacSummary.TryGetProperty("id", out var idEl) ? idEl.GetString() : null;
            if (string.IsNullOrWhiteSpace(hhVacId)) continue;

            using var vacDetailDoc = await SendGetAsync($"vacancies/{hhVacId}", token, ct);
            var vacRoot = vacDetailDoc?.RootElement ?? vacSummary;

            var (vacancy, created) = await UpsertVacancyFromJsonAsync(userId, hhVacId, vacRoot, ct);
            if (created) vacanciesImported++;
            else vacanciesUpdated++;

            using var negDoc = await SendGetAsync($"negotiations/response?vacancy_id={hhVacId}&per_page=50", token, ct)
                               ?? await SendGetAsync($"negotiations?vacancy_id={hhVacId}&per_page=50", token, ct);

            if (negDoc == null || !negDoc.RootElement.TryGetProperty("items", out var negItems) || negItems.ValueKind != JsonValueKind.Array)
                continue;

            Vacancy? vacWithSkills = null;

            foreach (var neg in negItems.EnumerateArray())
            {
                if (!neg.TryGetProperty("resume", out var resEl) || resEl.ValueKind != JsonValueKind.Object)
                    continue;

                var hhResumeId = resEl.TryGetProperty("id", out var rid) ? rid.GetString() : null;
                if (string.IsNullOrWhiteSpace(hhResumeId)) continue;

                var candidate = await _db.Candidates
                    .Include(c => c.CandidateSkills).ThenInclude(cs => cs.Skill)
                    .FirstOrDefaultAsync(c => c.OwnerId == userId && c.SourceId == (int)SourceEnum.Hh && c.ExternalId == hhResumeId, ct);

                if (candidate == null)
                {
                    using var fullResDoc = await SendGetAsync($"resumes/{hhResumeId}", token, ct);
                    var resSrc = fullResDoc?.RootElement ?? resEl;
                    var firstName = resSrc.TryGetProperty("first_name", out var fn) ? fn.GetString() : null;
                    var lastName = resSrc.TryGetProperty("last_name", out var ln) ? ln.GetString() : null;
                    var middleName = resSrc.TryGetProperty("middle_name", out var mn) ? mn.GetString() : null;
                    var altUrl = resSrc.TryGetProperty("alternate_url", out var au) ? au.GetString() : null;
                    var posTitle = resSrc.TryGetProperty("title", out var pt) ? pt.GetString()?.Trim() : null;
                    string? email = null, phone = null;
                    if (resSrc.TryGetProperty("contact", out var contactsEl) && contactsEl.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var ce in contactsEl.EnumerateArray())
                        {
                            var cType = ce.TryGetProperty("type", out var ctEl) && ctEl.TryGetProperty("id", out var ctid) ? ctid.GetString() : null;
                            if (cType == "email" && ce.TryGetProperty("value", out var ev) && ev.ValueKind == JsonValueKind.String)
                                email ??= ev.GetString();
                            else if (cType == "cell" && ce.TryGetProperty("value", out var pv) && pv.ValueKind == JsonValueKind.Object && pv.TryGetProperty("formatted", out var pf))
                                phone ??= pf.GetString();
                        }
                    }

                    int? candCityId = null;
                    if (resSrc.TryGetProperty("area", out var ca) && ca.ValueKind == JsonValueKind.Object)
                    {
                        var cName = ca.TryGetProperty("name", out var cn) ? cn.GetString()?.Trim() : null;
                        if (!string.IsNullOrWhiteSpace(cName))
                            candCityId = await GetOrCreateCityIdAsync(cName, ct);
                    }

                    int? posId = null;
                    if (!string.IsNullOrWhiteSpace(posTitle))
                        posId = await GetOrCreatePositionIdAsync(posTitle, ct);

                    int? candExpYears = null;
                    if (resSrc.TryGetProperty("total_experience", out var te) && te.ValueKind == JsonValueKind.Object &&
                        te.TryGetProperty("months", out var months) && months.ValueKind == JsonValueKind.Number)
                    {
                        candExpYears = (int)Math.Round(months.GetInt32() / 12.0);
                    }

                    candidate = new Candidate
                    {
                        OwnerId = userId,
                        Surname = Truncate(lastName, 100),
                        Name = Truncate(firstName, 100),
                        Patronymic = Truncate(middleName, 100),
                        Email = Truncate(email, 100),
                        Phone = Truncate(phone, 100),
                        CityId = candCityId,
                        PositionId = posId,
                        ExperienceYears = candExpYears,
                        SourceId = (int)SourceEnum.Hh,
                        ExternalId = hhResumeId,
                        SourceUrl = altUrl,
                        CreatedAt = now,
                        UpdatedAt = now
                    };

                    _db.Candidates.Add(candidate);
                    await _db.SaveChangesAsync(ct);

                    if (resSrc.TryGetProperty("skill_set", out var ssEl) && ssEl.ValueKind == JsonValueKind.Array)
                    {
                        var addedSkills = new HashSet<int>();
                        foreach (var sk in ssEl.EnumerateArray())
                        {
                            var skName = sk.GetString()?.Trim();
                            if (string.IsNullOrWhiteSpace(skName)) continue;
                            var skId = await GetOrCreateSkillIdAsync(skName, ct);
                            if (addedSkills.Add(skId))
                            {
                                _db.CandidateSkills.Add(new CandidateSkill { CandidateId = candidate.Id, SkillId = skId });
                            }
                        }
                        await _db.SaveChangesAsync(ct);
                        await _db.Entry(candidate).Collection(c => c.CandidateSkills).Query().Include(cs => cs.Skill).LoadAsync(ct);
                    }

                    candidatesImported++;
                }

                var appExists = await _db.Applications.AnyAsync(a => a.VacancyId == vacancy.Id && a.CandidateId == candidate.Id, ct);
                if (!appExists)
                {
                    vacWithSkills ??= await _db.Vacancies
                        .Include(v => v.VacancySkills).ThenInclude(vs => vs.Skill)
                        .FirstAsync(v => v.Id == vacancy.Id, ct);

                    var match = MatchScoringHelper.Calculate(
                        vacWithSkills.VacancySkills.Select(vs => (vs.Skill.Name, vs.IsRequired)),
                        vacWithSkills.ExperienceYears,
                        vacWithSkills.EducationId,
                        candidate.CandidateSkills.Select(cs => cs.Skill.Name),
                        candidate.ExperienceYears,
                        candidate.EducationId);

                    _db.Applications.Add(new Application
                    {
                        VacancyId = vacancy.Id,
                        CandidateId = candidate.Id,
                        Score = match.TotalScore,
                        SkillsScore = match.SkillsScore,
                        ExperienceScore = match.ExperienceScore,
                        EducationScore = match.EducationScore,
                        CreatedAt = now,
                        UpdatedAt = now
                    });
                    await _db.SaveChangesAsync(ct);
                    applicationsCreated++;
                }
            }
        }

        var msg = $"Синхронизация завершена: вакансий +{vacanciesImported} (обновлено {vacanciesUpdated}), кандидатов +{candidatesImported}, откликов +{applicationsCreated}.";
        await _activityLog.LogAsync("Синхронизация с hh.ru", "Vacancy", null, msg, userId, ct);

        return new HhSyncResultDTO(vacanciesImported, vacanciesUpdated, candidatesImported, applicationsCreated, msg);
    }

    private async Task<(Vacancy Vacancy, bool Created)> UpsertVacancyFromJsonAsync(int userId, string hhVacId, JsonElement vacRoot, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var title = vacRoot.TryGetProperty("name", out var nEl) ? nEl.GetString()?.Trim() : null;
        if (string.IsNullOrWhiteSpace(title)) title = $"Вакансия hh.ru #{hhVacId}";

        var rawDesc = vacRoot.TryGetProperty("description", out var dEl) ? dEl.GetString() : null;
        var description = FormatHhDescription(rawDesc);

        int? salaryFrom = null, salaryTo = null;
        if (vacRoot.TryGetProperty("salary", out var salEl) && salEl.ValueKind == JsonValueKind.Object)
        {
            if (salEl.TryGetProperty("from", out var sf) && sf.ValueKind == JsonValueKind.Number) salaryFrom = sf.GetInt32();
            if (salEl.TryGetProperty("to", out var st) && st.ValueKind == JsonValueKind.Number) salaryTo = st.GetInt32();
            if (salaryFrom.HasValue && salaryTo.HasValue && salaryFrom > salaryTo)
                (salaryFrom, salaryTo) = (salaryTo, salaryFrom);
        }

        int? cityId = null;
        if (vacRoot.TryGetProperty("area", out var areaEl) && areaEl.ValueKind == JsonValueKind.Object)
        {
            var cityName = areaEl.TryGetProperty("name", out var cn) ? cn.GetString()?.Trim() : null;
            if (!string.IsNullOrWhiteSpace(cityName))
                cityId = await GetOrCreateCityIdAsync(cityName, ct);
        }

        int? expYears = null;
        if (vacRoot.TryGetProperty("experience", out var expEl) && expEl.ValueKind == JsonValueKind.Object)
        {
            expYears = expEl.TryGetProperty("id", out var eid) ? eid.GetString() switch
            {
                "noExperience" => 0,
                "between1And3" => 1,
                "between3And6" => 3,
                "moreThan6" => 6,
                _ => null
            } : null;
        }

        var vacancy = await _db.Vacancies
            .Include(v => v.VacancySkills).ThenInclude(vs => vs.Skill)
            .FirstOrDefaultAsync(v => v.OwnerId == userId && v.SourceId == (int)SourceEnum.Hh && v.ExternalId == hhVacId, ct);

        bool created = false;
        if (vacancy == null)
        {
            vacancy = new Vacancy
            {
                OwnerId = userId,
                Title = title.Length > 200 ? title[..200] : title,
                Description = description,
                VacancyStatusId = (int)VacancyStatusEnum.Active,
                CityId = cityId,
                SourceId = (int)SourceEnum.Hh,
                ExternalId = hhVacId,
                SalaryFrom = salaryFrom,
                SalaryTo = salaryTo,
                ExperienceYears = expYears,
                CreatedAt = now,
                UpdatedAt = now
            };
            _db.Vacancies.Add(vacancy);
            await _db.SaveChangesAsync(ct);
            created = true;
        }
        else
        {
            vacancy.Title = title.Length > 200 ? title[..200] : title;
            vacancy.Description = description;
            vacancy.CityId = cityId;
            vacancy.SalaryFrom = salaryFrom;
            vacancy.SalaryTo = salaryTo;
            vacancy.ExperienceYears = expYears;
            vacancy.UpdatedAt = now;
        }

        if (vacRoot.TryGetProperty("key_skills", out var ksEl) && ksEl.ValueKind == JsonValueKind.Array)
        {
            var existingSkillIds = vacancy.VacancySkills.Select(vs => vs.SkillId).ToHashSet();
            foreach (var sk in ksEl.EnumerateArray())
            {
                var skName = sk.TryGetProperty("name", out var sn) ? sn.GetString()?.Trim() : null;
                if (string.IsNullOrWhiteSpace(skName)) continue;
                var skillId = await GetOrCreateSkillIdAsync(skName, ct);
                if (existingSkillIds.Add(skillId))
                {
                    vacancy.VacancySkills.Add(new VacancySkill { SkillId = skillId, IsRequired = true });
                }
            }
        }

        await _db.SaveChangesAsync(ct);

        return (vacancy, created);
    }

    private async Task<JsonDocument?> SendGetAsync(string relativeUrl, string? token, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, relativeUrl);
        if (!string.IsNullOrWhiteSpace(token))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
        using var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode)
        {
            var errBody = await resp.Content.ReadAsStringAsync(ct);
            _logger.LogWarning("hh.ru GET {Url} returned {Code}: {Body}", relativeUrl, (int)resp.StatusCode, errBody);
            return null;
        }
        await using var stream = await resp.Content.ReadAsStreamAsync(ct);
        return await JsonDocument.ParseAsync(stream, cancellationToken: ct);
    }

    private async Task<int> GetOrCreateCityIdAsync(string name, CancellationToken ct)
    {
        var trimmed = name.Trim();
        if (trimmed.Length > 200) trimmed = trimmed[..200];
        var existing = await _db.Cities.FirstOrDefaultAsync(c => c.Name.ToLower() == trimmed.ToLower(), ct);
        if (existing != null) return existing.Id;
        var city = new City { Name = trimmed };
        _db.Cities.Add(city);
        await _db.SaveChangesAsync(ct);
        return city.Id;
    }

    private async Task<int> GetOrCreatePositionIdAsync(string name, CancellationToken ct)
    {
        var trimmed = name.Trim();
        if (trimmed.Length > 100) trimmed = trimmed[..100];
        var existing = await _db.Positions.FirstOrDefaultAsync(p => p.Name.ToLower() == trimmed.ToLower(), ct);
        if (existing != null) return existing.Id;
        var pos = new Position { Name = trimmed };
        _db.Positions.Add(pos);
        await _db.SaveChangesAsync(ct);
        return pos.Id;
    }

    private async Task<int> GetOrCreateSkillIdAsync(string name, CancellationToken ct)
    {
        var trimmed = name.Trim();
        if (trimmed.Length > 100) trimmed = trimmed[..100];
        var existing = await _db.Skills.FirstOrDefaultAsync(s => s.Name.ToLower() == trimmed.ToLower(), ct);
        if (existing != null) return existing.Id;
        var skill = new Skill { Name = trimmed };
        _db.Skills.Add(skill);
        await _db.SaveChangesAsync(ct);
        return skill.Id;
    }

    public (bool Success, string? Url, string? Error) GetOAuthAuthorizeUrl(bool isLoginFlow = false)
    {
        if (string.IsNullOrWhiteSpace(_hhOptions.ClientId) || string.IsNullOrWhiteSpace(_hhOptions.ClientSecret))
            return (false, null, "Укажите Hh__ClientId и Hh__ClientSecret в .env");

        string payload;
        if (isLoginFlow)
        {
            payload = $"login:{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
        }
        else
        {
            var userId = _currentUser.UserId;
            if (!userId.HasValue)
                return (false, null, "Пользователь не авторизован");
            payload = $"link:{userId.Value}:{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
        }

        var state = _stateProtector.Protect(payload);
        var url = $"https://hh.ru/oauth/authorize?response_type=code&client_id={Uri.EscapeDataString(_hhOptions.ClientId)}&redirect_uri={Uri.EscapeDataString(_hhOptions.RedirectUri)}&state={Uri.EscapeDataString(state)}";
        return (true, url, null);
    }

    public async Task<(bool Success, bool IsLoginFlow, string? RedirectPath, string? Error)> HandleOAuthCallbackAsync(string code, string state, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_hhOptions.ClientId) || string.IsNullOrWhiteSpace(_hhOptions.ClientSecret))
            return (false, false, null, "Hh__ClientId / Hh__ClientSecret не настроены");

        bool isLoginFlow;
        int linkUserId = 0;
        try
        {
            var rawState = _stateProtector.Unprotect(state);
            var parts = rawState.Split(':');
            isLoginFlow = parts[0] == "login";
            if (!isLoginFlow && (parts.Length < 3 || !int.TryParse(parts[1], out linkUserId)))
                return (false, false, null, "Некорректный state");
            if (parts.Length < 2 || !long.TryParse(parts[^1], out var issuedAt) ||
                DateTimeOffset.UtcNow.ToUnixTimeSeconds() - issuedAt > 900)
                return (false, false, null, "Срок действия ссылки авторизации истёк");
        }
        catch
        {
            return (false, false, null, "Недействительный state");
        }

        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["client_id"] = _hhOptions.ClientId,
            ["client_secret"] = _hhOptions.ClientSecret,
            ["code"] = code,
            ["redirect_uri"] = _hhOptions.RedirectUri
        });

        using var resp = await _http.PostAsync("https://hh.ru/oauth/token", form, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
        {
            _logger.LogWarning("hh.ru OAuth token exchange failed ({Code}): {Body}", (int)resp.StatusCode, body);
            return (false, isLoginFlow, null, $"Ошибка обмена кода hh.ru ({(int)resp.StatusCode})");
        }

        using var doc = JsonDocument.Parse(body);
        var accessToken = doc.RootElement.TryGetProperty("access_token", out var at) ? at.GetString() : null;
        if (string.IsNullOrWhiteSpace(accessToken))
            return (false, isLoginFlow, null, "hh.ru не вернул access_token");

        if (!isLoginFlow)
        {
            await _userSettings.SaveHhTokenForUserAsync(linkUserId, accessToken, ct);
            await _activityLog.LogAsync("Привязка hh.ru OAuth", "UserSettings", linkUserId, "OAuth токен сохранён", linkUserId, ct);
            return (true, false, "/settings?hh=connected", null);
        }

        // Login / auto-register flow via GET /me
        using var meDoc = await SendGetAsync("me", accessToken, ct);
        if (meDoc == null)
            return (false, true, null, "Не удалось получить профиль hh.ru (/me)");

        var me = meDoc.RootElement;
        var hhUserId = me.TryGetProperty("id", out var idEl) ? idEl.GetString() : Guid.NewGuid().ToString("N")[..8];
        var email = me.TryGetProperty("email", out var emEl) ? emEl.GetString()?.Trim().ToLowerInvariant() : null;
        if (string.IsNullOrWhiteSpace(email))
            email = $"hh_{hhUserId}@hh.local";

        var firstName = me.TryGetProperty("first_name", out var fn) ? fn.GetString() : null;
        var lastName = me.TryGetProperty("last_name", out var ln) ? ln.GetString() : null;
        var displayName = string.Join(" ", new[] { firstName, lastName }.Where(s => !string.IsNullOrWhiteSpace(s))).Trim();
        if (string.IsNullOrWhiteSpace(displayName))
            displayName = $"hh_{hhUserId}";

        var user = await _db.Users
            .Include(u => u.Role)
            .FirstOrDefaultAsync(u => u.Email.ToLower() == email, ct);

        if (user == null)
        {
            var uniqueUserName = displayName;
            if (await _db.Users.AnyAsync(u => u.UserName.ToLower() == uniqueUserName.ToLower(), ct))
                uniqueUserName = $"{displayName}_{hhUserId}";

            user = new User
            {
                Email = email,
                UserName = uniqueUserName,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(Guid.NewGuid().ToString("N")),
                RoleId = (int)RoleEnum.Hr,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };
            _db.Users.Add(user);
            await _db.SaveChangesAsync(ct);
            await _db.Entry(user).Reference(u => u.Role).LoadAsync(ct);
        }

        if (!user.IsActive)
            return (false, true, null, "Аккаунт заблокирован");

        await _userSettings.SaveHhTokenForUserAsync(user.Id, accessToken, ct);

        var roleName = user.Role?.Name ?? "HR";
        var httpContext = _httpContextAccessor.HttpContext;
        if (httpContext != null)
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new(ClaimTypes.Name, user.UserName),
                new(ClaimTypes.Email, user.Email),
                new(ClaimTypes.Role, roleName)
            };
            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            await httpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                new ClaimsPrincipal(identity),
                new AuthenticationProperties { IsPersistent = true, ExpiresUtc = DateTimeOffset.UtcNow.AddDays(14) });
        }

        await _activityLog.LogAsync("Вход через hh.ru OAuth", "User", user.Id, user.Email, user.Id, ct);
        var redirect = string.Equals(roleName, "Admin", StringComparison.OrdinalIgnoreCase) ? "/admin" : "/workspace";
        return (true, true, redirect, null);
    }

    private static string? Truncate(string? value, int maxLength) =>
        string.IsNullOrEmpty(value) || value.Length <= maxLength ? value : value[..maxLength];

    private async Task<string?> TryGetDecryptedTokenAsync(int userId, CancellationToken ct)
    {
        try
        {
            return await _userSettings.GetDecryptedHhTokenAsync(userId, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Не удалось расшифровать токен hh.ru для пользователя #{UserId}", userId);
            return null;
        }
    }

    private static string? FormatHhDescription(string? rawHtml)
    {
        if (string.IsNullOrWhiteSpace(rawHtml))
            return null;

        var s = Regex.Replace(rawHtml, @"<\s*br\s*/?\s*>", "\n", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"</\s*(?:p|div|h[1-6]|ul|ol)\s*>", "\n", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"<\s*li[^>]*>", "\n• ", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"</\s*li\s*>", "", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"<[^>]+>", " ");
        s = WebUtility.HtmlDecode(s);

        var lines = s.Split('\n')
            .Select(line => Regex.Replace(line, @"[ \t\r]+", " ").Trim());
        var normalized = string.Join("\n", lines);
        normalized = Regex.Replace(normalized, @"\n{3,}", "\n\n").Trim();

        return string.IsNullOrWhiteSpace(normalized) ? null : normalized;
    }

    private async Task<string?> GetAppTokenAsync(CancellationToken ct)
    {
        await _appTokenLock.WaitAsync(ct);
        try
        {
            if (!string.IsNullOrWhiteSpace(_cachedAppToken) && DateTime.UtcNow < _appTokenExpiresAt)
                return _cachedAppToken;

            if (string.IsNullOrWhiteSpace(_hhOptions.ClientId) || string.IsNullOrWhiteSpace(_hhOptions.ClientSecret))
            {
                _lastAppTokenError = "Hh__ClientId / Hh__ClientSecret не заданы";
                return null;
            }

            try
        {
            using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = _hhOptions.ClientId,
                ["client_secret"] = _hhOptions.ClientSecret
            });

            using var resp = await _http.PostAsync("https://api.hh.ru/token", form, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
            {
                _lastAppTokenError = $"token {(int)resp.StatusCode}: {body}";
                _logger.LogWarning("hh.ru client_credentials failed ({Code}): {Body}", (int)resp.StatusCode, body);
                return null;
            }

            using var doc = JsonDocument.Parse(body);
            var token = doc.RootElement.TryGetProperty("access_token", out var at) ? at.GetString() : null;
            var expiresIn = doc.RootElement.TryGetProperty("expires_in", out var ei) && ei.ValueKind == JsonValueKind.Number
                ? ei.GetInt32()
                : 3600;

            if (!string.IsNullOrWhiteSpace(token))
            {
                _cachedAppToken = token;
                _appTokenExpiresAt = DateTime.UtcNow.AddSeconds(Math.Max(60, expiresIn - 60));
                _lastAppTokenError = null;
            }
            return _cachedAppToken;
        }
            catch (Exception ex)
            {
                _lastAppTokenError = ex.Message;
                _logger.LogWarning(ex, "Не удалось получить app-токен hh.ru");
                return null;
            }
        }
        finally
        {
            _appTokenLock.Release();
        }
    }
}