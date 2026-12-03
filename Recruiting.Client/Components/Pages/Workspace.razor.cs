using Microsoft.AspNetCore.Components;
using MudBlazor;
using Recruiting.Client.Components.Dialogs;
using Recruiting.Client.Interfaces;
using Recruiting.Shared.DTOs;
using Recruiting.Shared.Enums;
using Recruiting.Shared.Helpers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using static System.Runtime.InteropServices.JavaScript.JSType;

namespace Recruiting.Client.Components.Pages;

public partial class Workspace
{
    [Inject] private IVacancyServiceClient VacancyService { get; set; } = default!;
    [Inject] private IApplicationServiceClient ApplicationService { get; set; } = default!;
    [Inject] private ICandidateServiceClient CandidateService { get; set; } = default!;
    [Inject] private IDictionaryServiceClient DictionaryService { get; set; } = default!;
    [Inject] private IHhServiceClient HhService { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;
    [Inject] private IDialogService DialogService { get; set; } = default!;

    [SupplyParameterFromQuery(Name = "vacId")]
    public string? VacancyId { get; set; }

    private bool _isLoading = true;
    private bool _isSyncingHh = false;
    private string _search = "";
    private int _currentPage = 1;
    private const int PageSize = 10;
    private string SearchText
    {
        get => _search;
        set { if (_search != value) { _search = value; _currentPage = 1; } }
    }
    private string _currentStatus = "all"; // "all" или Id статуса в виде строки
    private int _selectedCandId = 0;
    private string _selectedVacId = "";

    // Данные всех справочников
    private ReferenceDataDTO? _references;
    private List<VacancyDTO> _vacancies = new();

    // Список вкладок (строятся динамически из FunnelStatuses)
    private List<(string Key, string Title)> _statusTabs = new()
    {
        ("all", "Все")
    };

    // Доступные этапы воронки из справочника
    public IReadOnlyList<DictionaryDTO> FunnelStages => _references?.FunnelStatuses ?? (IReadOnlyList<DictionaryDTO>)Array.Empty<DictionaryDTO>();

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
        public string Status => StatusId.ToString();
        public int StatusId { get; set; }
        public string StatusName { get; set; } = "";
        public string LastJob { get; set; } = "";
        public string Phone { get; set; } = "";
        public string Telegram { get; set; } = "";
        public string Experience { get; set; } = "";
        public string[] Skills { get; set; } = Array.Empty<string>();
        public decimal? MatchScore { get; set; }
        public bool IsFromPool => ApplicationId == 0;
        public NlpResumeResponse? ParsedProfile { get; set; }
        public string? AnonymizedResumeText { get; set; }
        public string EducationName { get; set; } = "";
    }

    private List<CandModel> _list = new();

    private IEnumerable<CandModel> FilteredList =>
        _list.Where(c =>
            (_currentStatus == "all" || c.Status == _currentStatus) &&
            (string.IsNullOrWhiteSpace(_search) ||
             c.Name.Contains(_search, StringComparison.OrdinalIgnoreCase) ||
             c.Position.Contains(_search, StringComparison.OrdinalIgnoreCase)));

    private int TotalPages => Math.Max(1, (int)Math.Ceiling(FilteredList.Count() / (double)PageSize));
    private IEnumerable<CandModel> PagedList => FilteredList.Skip((Math.Clamp(_currentPage, 1, TotalPages) - 1) * PageSize).Take(PageSize);
    private void GoToPage(int page) => _currentPage = Math.Clamp(page, 1, TotalPages);
    private CandModel? CurrentCand => _list.FirstOrDefault(c => c.Id == _selectedCandId);

    protected override async Task OnInitializedAsync()
    {
        await LoadDataAsync();
    }

    private async Task LoadDataAsync()
    {
        _isLoading = true;
        try
        {
            // 1. Получаем справочники с бэкенда
            _references = await DictionaryService.GetBootstrapAsync();

            // Динамически заполняем вкладки статусов воронки
            _statusTabs = new List<(string Key, string Title)>
            {
                ("all", "Все"),
                (((int)FunnelStatusEnum.New).ToString(), "Новый")
            };

            // 2. Получаем вакансии
            var vacResult = await VacancyService.GetVacanciesAsync(new VacancyFilter { PageSize = 100 });
            _vacancies = vacResult?.Items ?? new List<VacancyDTO>();

            if (!string.IsNullOrEmpty(VacancyId) && _vacancies.Any(v => v.Id.ToString() == VacancyId))
            {
                _selectedVacId = VacancyId;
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
                StatusId: null,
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

                var statusTitle = _references?.FunnelStatuses?.FirstOrDefault(s => s.Id == app.ApplicationStatusId)?.Name
                                  ?? app.ApplicationStatusName;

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
                    Age = "",
                    StatusId = app.ApplicationStatusId,
                    StatusName = statusTitle,
                    LastJob = candidate?.SourceName ?? "Прямой отклик",
                    Phone = candidate?.Phone ?? "–",
                    Telegram = candidate?.Email ?? "–",
                    Experience = candidate?.ExperienceYears.HasValue == true ? $"{candidate.ExperienceYears} лет" : "Без опыта",
                    Skills = candidate?.Skills?.Select(s => s.SkillName).ToArray() ?? Array.Empty<string>(),
                    ParsedProfile = candidate?.ParsedProfile,
                    AnonymizedResumeText = candidate?.AnonymizedResumeText,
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
                    StatusId = 0,
                    StatusName = "Из базы",
                    LastJob = cand.SourceName,
                    Phone = cand.Phone ?? "–",
                    Telegram = cand.Email ?? "–",
                    Experience = cand.ExperienceYears.HasValue ? $"{cand.ExperienceYears} лет" : "Без опыта",
                    Skills = cand.Skills.Select(s => s.SkillName).ToArray(),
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

    // Перевод кандидата на любой этап из справочника
    private async Task ChangeCandidateStageAsync(CandModel cand, int targetStageId)
    {
        var (success, error) = await ApplicationService.ChangeStageAsync(cand.ApplicationId, new ChangeStageRequest(targetStageId));
        if (success)
        {
            cand.StatusId = targetStageId;
            cand.StatusName = _references?.FunnelStatuses?.FirstOrDefault(s => s.Id == targetStageId)?.Name ?? "Обновлен";
            Snackbar.Add($"Кандидат переведен на этап: {cand.StatusName}", Severity.Success);
            StateHasChanged();
        }
        else
        {
            Snackbar.Add(error ?? "Не удалось сменить этап", Severity.Error);
        }
    }

    // Быстрый отказ (находит ID статуса со словом 'Отказ' из справочника)
    private async Task RejectCandidateAsync(CandModel cand)
    {
        var rejectStage = _references?.FunnelStatuses?.FirstOrDefault(s => s.Name.Contains("Отказ", StringComparison.OrdinalIgnoreCase));
        if (rejectStage != null)
        {
            await ChangeCandidateStageAsync(cand, rejectStage.Id);
        }
        else
        {
            Snackbar.Add("Статус отказа не найден в справочнике", Severity.Warning);
        }
    }

    private string GetStatusName(string status)
    {
        if (int.TryParse(status, out var id))
        {
            var found = _references?.FunnelStatuses?.FirstOrDefault(s => s.Id == id);
            if (found != null) return found.Name;
        }
        return status;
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
            new CreateApplicationRequest(vacId, cand.Id, (int)Recruiting.Shared.Enums.FunnelStatusEnum.New));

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
    private async Task SelectCandidateAsync(CandModel c)
    {
        _selectedCandId = c.Id;
        if (c.ParsedProfile == null)
        {
            var full = await CandidateService.GetByIdAsync(c.Id);
            if (full != null)
            {
                c.ParsedProfile = full.ParsedProfile;
                c.AnonymizedResumeText = full.AnonymizedResumeText;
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
                c.GithubUrl = full.ParsedProfile?.PiiVault?.Contacts?.Github;
                c.LinkedinUrl = full.ParsedProfile?.PiiVault?.Contacts?.Linkedin;
                c.HasManagementExperience = full.ParsedProfile?.CandidateProfile?.Management?.HasManagementExperience ?? false;
                c.MaxTeamSize = full.ParsedProfile?.CandidateProfile?.Management?.MaxTeamSize;
            }
        }
    }
}