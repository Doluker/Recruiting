using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.JSInterop;
using MudBlazor;
using Recruiting.Client.Components.Dialogs;
using Recruiting.Client.Interfaces;
using Recruiting.Shared.DTOs;
using Recruiting.Shared.Helpers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;

namespace Recruiting.Client.Components.Pages;

public partial class Workspace
{
    [Inject] private IVacancyServiceClient VacancyService { get; set; } = default!;
    [Inject] private IApplicationServiceClient ApplicationService { get; set; } = default!;
    [Inject] private ICandidateServiceClient CandidateService { get; set; } = default!;
    [Inject] private IDictionaryServiceClient DictionaryService { get; set; } = default!;
    [Inject] private IHhServiceClient HhService { get; set; } = default!;
    [Inject] private IActivityLogServiceClient ActivityLogService { get; set; } = default!;
    [Inject] private AuthenticationStateProvider AuthStateProvider { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;
    [Inject] private IDialogService DialogService { get; set; } = default!;

    [SupplyParameterFromQuery(Name = "vacId")]
    public string? VacancyId { get; set; }

    private bool _isLoading = true;
    private bool _isSyncingHh = false;
    private string? _recruiterEmail;
    private string _search = "";
    private int _currentPage = 1;
    private const int PageSize = 10;
    private string SearchText
    {
        get => _search;
        set { if (_search != value) { _search = value; _currentPage = 1; } }
    }
    private int _activeTab = 1;
    private string _vacancySearch = "";
    private int _selectedCandId = 0;
    private string _selectedVacId = "";

    // Данные всех справочников
    private ReferenceDataDTO? _references;
    private List<VacancyDTO> _vacancies = new();

    public class CandModel
    {
        public int Id { get; set; }
        public int ApplicationId { get; set; }
        public string Position { get; set; } = "";
        public int Salary { get; set; }
        public string SalaryCurrency { get; set; } = "RUB";
        public string? SalaryTaxType { get; set; }
        public string? GithubUrl { get; set; }
        public string? LinkedinUrl { get; set; }
        public int? LatestResumeFileId { get; set; }
        public bool HasManagementExperience { get; set; }
        public int? MaxTeamSize { get; set; }
        public string Name { get; set; } = "";
        public string City { get; set; } = "";
        public string Age { get; set; } = "";
        public string LastJob { get; set; } = "";
        public string Phone { get; set; } = "";
        public string? Email { get; set; }
        public string? TelegramHandle { get; set; }
        public string? SourceUrl { get; set; }
        public string Experience { get; set; } = "";
        public string[] Skills { get; set; } = Array.Empty<string>();
        public decimal? MatchScore { get; set; }
        public bool IsFromPool => ApplicationId == 0;
        public NlpResumeResponse? ParsedProfile { get; set; }

        public string EducationName { get; set; } = "";
    }

    private List<CandModel> _list = new();

    private IEnumerable<CandModel> FilteredList =>
        _list.Where(c =>
            string.IsNullOrWhiteSpace(_search) ||
            c.Name.Contains(_search, StringComparison.OrdinalIgnoreCase) ||
            c.Position.Contains(_search, StringComparison.OrdinalIgnoreCase));

    private int TotalPages => Math.Max(1, (int)Math.Ceiling(FilteredList.Count() / (double)PageSize));
    private IEnumerable<CandModel> PagedList => FilteredList.Skip((Math.Clamp(_currentPage, 1, TotalPages) - 1) * PageSize).Take(PageSize);
    private void GoToPage(int page) => _currentPage = Math.Clamp(page, 1, TotalPages);
    private CandModel? CurrentCand => _list.FirstOrDefault(c => c.Id == _selectedCandId);

    private IEnumerable<VacancyDTO> FilteredVacancies =>
        _vacancies.Where(v =>
            string.IsNullOrWhiteSpace(_vacancySearch) ||
            v.Title.Contains(_vacancySearch, StringComparison.OrdinalIgnoreCase) ||
            (v.CityName?.Contains(_vacancySearch, StringComparison.OrdinalIgnoreCase) ?? false));

    private VacancyDTO? CurrentVacancy =>
        int.TryParse(_selectedVacId, out var id) ? _vacancies.FirstOrDefault(v => v.Id == id) : null;

    protected override async Task OnInitializedAsync()
    {
        var authState = await AuthStateProvider.GetAuthenticationStateAsync();
        _recruiterEmail = authState.User.FindFirst(ClaimTypes.Email)?.Value;
        await LoadDataAsync();
    }

    private async Task LoadDataAsync()
    {
        _isLoading = true;
        try
        {
            // 1. Получаем справочники с бэкенда
            _references = await DictionaryService.GetBootstrapAsync();

            // 2. Получаем вакансии
            var vacResult = await VacancyService.GetVacanciesAsync(new VacancyFilter { PageSize = 100 });
            _vacancies = vacResult?.Items ?? new List<VacancyDTO>();

            if (!string.IsNullOrEmpty(VacancyId) && _vacancies.Any(v => v.Id.ToString() == VacancyId))
            {
                _selectedVacId = VacancyId;
                _activeTab = 2;
            }
            else
            {
                _selectedVacId = _vacancies.FirstOrDefault()?.Id.ToString() ?? "";
            }

            // 3. Загружаем отклики по вакансии
            if (int.TryParse(_selectedVacId, out var currentVacId))
            {
                await LoadCandidatesForVacancyAsync(currentVacId);
            }
        }
        catch (Exception ex)
        {
            Snackbar.Add($"Ошибка загрузки данных: {ex.Message}", Severity.Error);
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async Task HandleVacancyChanged(ChangeEventArgs e)
    {
        _selectedVacId = e.Value?.ToString() ?? "";
        if (int.TryParse(_selectedVacId, out var vacId))
        {
            await LoadCandidatesForVacancyAsync(vacId);
        }
    }

    private async Task LoadCandidatesForVacancyAsync(int vacancyId)
    {
        try
        {
            var currentVacancy = _vacancies.FirstOrDefault(v => v.Id == vacancyId);

            // 1. Текущие отклики по вакансии
            var appsResult = await ApplicationService.GetApplicationsAsync(new ApplicationFilter(
                VacancyId: vacancyId,
                CandidateId: null,
                Page: 1,
                PageSize: 100));

            var applications = appsResult?.Items ?? new List<ApplicationDTO>();
            _currentPage = 1;
            if (currentVacancy != null)
            {
                var vacIdx = _vacancies.FindIndex(v => v.Id == vacancyId);
                if (vacIdx >= 0)
                {
                    _vacancies[vacIdx] = currentVacancy with { ApplicationsCount = appsResult?.Total ?? applications.Count };
                }
            }
            var poolResult = await CandidateService.GetCandidatesAsync(new CandidateFilter(PageSize: 100));
            var poolCandidates = poolResult?.Items ?? new List<CandidateDTO>();
            var poolById = poolCandidates.ToDictionary(c => c.Id);
            var newCandidatesList = new List<CandModel>();
            var appliedCandidateIds = new HashSet<int>();

            foreach (var app in applications)
            {
                appliedCandidateIds.Add(app.CandidateId);
                if (!poolById.TryGetValue(app.CandidateId, out var candidate))
                {
                    candidate = await CandidateService.GetByIdAsync(app.CandidateId);
                }
                var fullName = candidate != null
                    ? $"{candidate.Surname} {candidate.Name} {candidate.Patronymic}".Trim()
                    : app.CandidateName;

                decimal? score = app.Score;
                if (!score.HasValue && currentVacancy != null && candidate != null)
                {
                    score = MatchScoringHelper.Calculate(
                        currentVacancy.Skills.Select(s => (s.SkillName, s.IsRequired)),
                        currentVacancy.ExperienceYears,
                        currentVacancy.EducationId,
                        candidate.Skills.Select(s => s.SkillName),
                        candidate.ExperienceYears,
                        candidate.EducationId).TotalScore;
                }

                newCandidatesList.Add(new CandModel
                {
                    Id = app.CandidateId,
                    ApplicationId = app.Id,
                    Position = candidate?.PositionName ?? app.VacancyTitle,
                    MatchScore = score,
                    Name = fullName,
                    City = candidate?.CityName ?? "Город не указан",
                    Age = candidate?.ParsedProfile?.PiiVault?.Age is int candAge ? $"{candAge} лет" : "",
                    LastJob = candidate?.SourceName ?? "Прямой отклик",
                    Phone = candidate?.Phone ?? "–",
                    Email = candidate?.Email,
                    SourceUrl = candidate?.SourceUrl,
                    Experience = candidate?.ExperienceYears.HasValue == true ? $"{candidate.ExperienceYears} лет" : "Без опыта",
                    Skills = MergeCandidateSkills(candidate),
                    ParsedProfile = candidate?.ParsedProfile,

                    EducationName = candidate?.EducationName ?? "",
                    LatestResumeFileId = candidate?.LatestResumeFileId
                });
            }

            // 2. Подходящие кандидаты из общей базы (которые ещё не откликнулись)

            foreach (var cand in poolCandidates)
            {
                if (appliedCandidateIds.Contains(cand.Id))
                    continue;

                decimal? score = null;
                if (currentVacancy != null)
                {
                    score = MatchScoringHelper.Calculate(
                        currentVacancy.Skills.Select(s => (s.SkillName, s.IsRequired)),
                        currentVacancy.ExperienceYears,
                        currentVacancy.EducationId,
                        cand.Skills.Select(s => s.SkillName),
                        cand.ExperienceYears,
                        cand.EducationId).TotalScore;
                }

                if (!score.HasValue || score.Value < 60m)
                    continue;

                var fullName = $"{cand.Surname} {cand.Name} {cand.Patronymic}".Trim();
                newCandidatesList.Add(new CandModel
                {
                    Id = cand.Id,
                    ApplicationId = 0, // Из общей базы
                    Position = cand.PositionName ?? "Кандидат из базы",
                    MatchScore = score,
                    Name = string.IsNullOrWhiteSpace(fullName) ? $"Кандидат #{cand.Id}" : fullName,
                    City = cand.CityName ?? "Город не указан",
                    Age = "",
                    LastJob = cand.SourceName,
                    Phone = cand.Phone ?? "–",
                    Email = cand.Email,
                    SourceUrl = cand.SourceUrl,
                    Experience = cand.ExperienceYears.HasValue ? $"{cand.ExperienceYears} лет" : "Без опыта",
                    Skills = MergeCandidateSkills(cand),
                    LatestResumeFileId = cand.LatestResumeFileId
                });
            }

            // Сортируем: сначала отклики, затем по убыванию процента совпадения
            _list = newCandidatesList
                .OrderByDescending(c => !c.IsFromPool)
                .ThenByDescending(c => c.MatchScore ?? 0m)
                .ToList();
            if (_list.FirstOrDefault() != null)
                await SelectCandidateAsync(_list[0]);

            _selectedCandId = _list.FirstOrDefault()?.Id ?? 0;
        }
        catch (Exception ex)
        {
            Snackbar.Add($"Ошибка загрузки кандидатов: {ex.Message}", Severity.Error);
        }
    }

    private Task InviteToInterviewAsync(CandModel cand)
    {
        var text = $"Здравствуйте, {cand.Name}!\nБлагодарим за отклик на вакансию «{CurrentVacancyTitle}». Нас заинтересовало ваше резюме, и мы хотели бы пригласить вас на собеседование. Подскажите, пожалуйста, в какие дни и время вам удобно пообщаться?";
        return HandleHhDecisionAsync(cand, "Приглашение на собеседование (hh.ru)", text, "Текст приглашения скопирован в буфер обмена");
    }

    private Task RejectCandidateAsync(CandModel cand)
    {
        var text = $"Здравствуйте, {cand.Name}!\nБлагодарим вас за интерес к вакансии «{CurrentVacancyTitle}» и уделённое время. К сожалению, на данный момент мы не готовы продолжить рассмотрение вашей кандидатуры. Будем рады оставаться на связи и вернуться к общению при появлении подходящих задач.";
        return HandleHhDecisionAsync(cand, "Отказ (hh.ru)", text, "Текст отказа скопирован в буфер обмена");
    }

    private async Task HandleHhDecisionAsync(CandModel cand, string logChannel, string templateText, string copiedMessage)
    {
        try
        {
            await JS.InvokeVoidAsync("navigator.clipboard.writeText", templateText);
            Snackbar.Add($"{copiedMessage} — вставьте его на hh.ru", Severity.Info);
        }
        catch
        {
            Snackbar.Add("Откроется hh.ru (не удалось скопировать шаблон в буфер)", Severity.Warning);
        }

        await LogContactAsync(logChannel, cand);
        await JS.InvokeVoidAsync("open", GetHeadHunterUrl(cand), "_blank", "noopener");
    }

    private string GetResponsesWord(int count)
    {
        var mod10 = count % 10;
        var mod100 = count % 100;
        if (mod10 == 1 && mod100 != 11) return "отклик";
        if (mod10 >= 2 && mod10 <= 4 && (mod100 < 10 || mod100 >= 20)) return "отклика";
        return "откликов";
    }
    private async Task SyncWithHhAsync()
    {
        if (_isSyncingHh) return;
        _isSyncingHh = true;
        try
        {
            var (result, error) = await HhService.SyncAsync();
            if (error != null)
            {
                Snackbar.Add(error, Severity.Error);
                return;
            }
            if (result != null)
            {
                Snackbar.Add(result.Message, Severity.Success);
                await LoadDataAsync();
            }
        }
        finally
        {
            _isSyncingHh = false;
        }
    }

    private async Task OpenImportHhVacancyDialog()
    {
        var options = new DialogOptions { MaxWidth = MaxWidth.Medium, FullWidth = true, CloseButton = true };
        var dialog = await DialogService.ShowAsync<ImportHhVacancyDialog>("Поиск вакансий на hh.ru", options);
        var result = await dialog.Result;

        if (result is { Canceled: false, Data: int importedVacancyId })
        {
            var vacResult = await VacancyService.GetVacanciesAsync(new VacancyFilter { PageSize = 100 });
            _vacancies = vacResult?.Items ?? new List<VacancyDTO>();
            _selectedVacId = importedVacancyId.ToString();
            await LoadCandidatesForVacancyAsync(importedVacancyId);
        }
    }

    private async Task OpenUploadResumeDialog()
    {
        int? vacId = int.TryParse(_selectedVacId, out var id) ? id : null;
        var parameters = new DialogParameters<UploadResumeDialog>
        {
            { x => x.VacancyId, vacId }
        };
        var options = new DialogOptions { MaxWidth = MaxWidth.Medium, FullWidth = true, CloseButton = true };
        var dialog = await DialogService.ShowAsync<UploadResumeDialog>("Загрузка резюме", parameters, options);
        await dialog.Result;

        if (vacId.HasValue)
        {
            await LoadCandidatesForVacancyAsync(vacId.Value);
        }
    }
    private async Task SwitchTabAsync(int tab)
    {
        _activeTab = tab;
        if (tab == 2 && int.TryParse(_selectedVacId, out var vacId))
        {
            await LoadCandidatesForVacancyAsync(vacId);
        }
    }

    private void SelectVacancyInTab(VacancyDTO vac) => _selectedVacId = vac.Id.ToString();


    private async Task OpenEditVacancyDialog(VacancyDTO vac)
    {
        var parameters = new DialogParameters<CreateVacancyDialog>
        {
            { x => x.References, _references },
            { x => x.EditVacancy, vac }
        };
        var options = new DialogOptions { MaxWidth = MaxWidth.Medium, FullWidth = true, CloseButton = true };
        var dialog = await DialogService.ShowAsync<CreateVacancyDialog>("Редактирование вакансии", parameters, options);
        var result = await dialog.Result;

        if (result is { Canceled: false })
        {
            var vacResult = await VacancyService.GetVacanciesAsync(new VacancyFilter { PageSize = 100 });
            _vacancies = vacResult?.Items ?? new List<VacancyDTO>();
            _selectedVacId = vac.Id.ToString();
            if (_activeTab == 2)
                await LoadCandidatesForVacancyAsync(vac.Id);
        }
    }

    private async Task DeleteVacancyAsync(VacancyDTO vac)
    {
        var confirmed = await DialogService.ShowMessageBoxAsync(
            "Удаление вакансии",
            $"Удалить вакансию «{vac.Title}» и все связанные с ней отклики?",
            yesText: "Удалить",
            cancelText: "Отмена");

        if (confirmed != true)
            return;

        var deleted = await VacancyService.DeleteVacancyAsync(vac.Id);
        if (!deleted)
        {
            Snackbar.Add("Не удалось удалить вакансию", Severity.Error);
            return;
        }

        _vacancies.RemoveAll(v => v.Id == vac.Id);
        _selectedVacId = _vacancies.FirstOrDefault()?.Id.ToString() ?? "";
        _list.Clear();
        _selectedCandId = 0;
        if (int.TryParse(_selectedVacId, out var nextVacId))
        {
            await LoadCandidatesForVacancyAsync(nextVacId);
        }
        Snackbar.Add($"Вакансия «{vac.Title}» удалена", Severity.Success);
    }

    private static string FormatVacancySalary(VacancyDTO v) => (v.SalaryFrom, v.SalaryTo) switch
    {
        ( > 0, > 0) => $"{v.SalaryFrom:N0} – {v.SalaryTo:N0} ₽",
        ( > 0, _) => $"от {v.SalaryFrom:N0} ₽",
        (_, > 0) => $"до {v.SalaryTo:N0} ₽",
        _ => "З/п не указана"
    };

    private async Task OpenCreateVacancyDialog()
    {
        var parameters = new DialogParameters<CreateVacancyDialog>
        {
            { x => x.References, _references }
        };
        var options = new DialogOptions { MaxWidth = MaxWidth.Medium, FullWidth = true, CloseButton = true };
        var dialog = await DialogService.ShowAsync<CreateVacancyDialog>("Создание вакансии", parameters, options);
        var result = await dialog.Result;

        if (result is { Canceled: false, Data: int newVacancyId })
        {
            var vacResult = await VacancyService.GetVacanciesAsync(new VacancyFilter { PageSize = 100 });
            _vacancies = vacResult?.Items ?? new List<VacancyDTO>();
            _selectedVacId = newVacancyId.ToString();
            await LoadCandidatesForVacancyAsync(newVacancyId);
        }
    }

    private async Task InviteFromPoolAsync(CandModel cand)
    {
        if (!int.TryParse(_selectedVacId, out var vacId)) return;

        var (success, error, _) = await ApplicationService.CreateApplicationAsync(
            new CreateApplicationRequest(vacId, cand.Id));

        if (success)
        {
            Snackbar.Add($"{cand.Name} добавлен(а) в вакансию", Severity.Success);
            await LoadCandidatesForVacancyAsync(vacId);
        }
        else
        {
            Snackbar.Add(error ?? "Ошибка добавления", Severity.Error);
        }
    }

    private async Task DeleteCandidateAsync(CandModel cand)
    {
        var message = cand.IsFromPool
            ? $"Удалить кандидата «{cand.Name}» из базы и все его файлы резюме?"
            : $"Удалить отклик на вакансию и самого кандидата «{cand.Name}»?";

        var confirmed = await DialogService.ShowMessageBoxAsync(
            "Удаление кандидата",
            message,
            yesText: "Удалить",
            cancelText: "Отмена");

        if (confirmed != true)
            return;

        if (!cand.IsFromPool && cand.ApplicationId > 0)
        {
            var (appDeleted, appError) = await ApplicationService.DeleteApplicationAsync(cand.ApplicationId);
            if (!appDeleted)
            {
                Snackbar.Add(appError ?? "Ошибка удаления отклика", Severity.Error);
                return;
            }
        }

        var (candDeleted, candError) = await CandidateService.DeleteCandidateAsync(cand.Id);
        if (!candDeleted)
        {
            Snackbar.Add(candError ?? "Ошибка удаления кандидата", Severity.Error);
            return;
        }

        Snackbar.Add(
            cand.IsFromPool ? $"Кандидат «{cand.Name}» удалён" : $"Отклик и кандидат «{cand.Name}» удалены",
            Severity.Success);

        if (int.TryParse(_selectedVacId, out var vacId))
            await LoadCandidatesForVacancyAsync(vacId);
    }

    private async Task SelectCandidateAsync(CandModel c)
    {
        _selectedCandId = c.Id;
        if (c.ParsedProfile == null)
        {
            CandidateDTO? full;
            try
            {
                full = await CandidateService.GetByIdAsync(c.Id);
            }
            catch (Exception ex)
            {
                Snackbar.Add($"Не удалось загрузить профиль кандидата: {ex.Message}", Severity.Error);
                return;
            }
            if (full != null)
            {
                c.ParsedProfile = full.ParsedProfile;

                c.EducationName = full.EducationName ?? "";
                c.LatestResumeFileId ??= full.LatestResumeFileId;
                if (full.ParsedProfile?.PiiVault?.Age is int age)
                    c.Age = $"{age} лет";
                var comp = full.ParsedProfile?.CandidateProfile?.Compensation.FirstOrDefault();
                if (comp?.AmountMin is int sal)
                {
                    c.Salary = sal;
                    c.SalaryCurrency = string.IsNullOrWhiteSpace(comp.Currency) ? "RUB" : comp.Currency;
                    c.SalaryTaxType = comp.TaxType;
                }
                c.Email ??= full.Email;
                c.SourceUrl ??= full.SourceUrl;
                c.TelegramHandle = full.ParsedProfile?.PiiVault?.Contacts?.Telegram;
                c.GithubUrl = full.ParsedProfile?.PiiVault?.Contacts?.Github;
                c.LinkedinUrl = full.ParsedProfile?.PiiVault?.Contacts?.Linkedin;
                c.HasManagementExperience = full.ParsedProfile?.CandidateProfile?.Management?.HasManagementExperience ?? false;
                c.MaxTeamSize = full.ParsedProfile?.CandidateProfile?.Management?.MaxTeamSize;
                c.Skills = MergeCandidateSkills(full);
            }
        }
    }

    private static string[] MergeCandidateSkills(CandidateDTO? candidate)
    {
        if (candidate == null) return Array.Empty<string>();
        var fromDb = candidate.Skills?.Select(s => s.SkillName) ?? Enumerable.Empty<string>();
        var fromExp = candidate.ParsedProfile?.CandidateProfile?.ExperienceTimeline
            .SelectMany(e => e.Stack) ?? Enumerable.Empty<string>();
        return fromDb
            .Concat(fromExp)
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private string CurrentVacancyTitle =>
        _vacancies.FirstOrDefault(v => v.Id.ToString() == _selectedVacId)?.Title ?? "вакансию";

    private Task LogContactAsync(string channel, CandModel cand) =>
        ActivityLogService.LogContactAsync(channel, cand.Id, $"{cand.Name} ({CurrentVacancyTitle})");
}