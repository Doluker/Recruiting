#nullable enable
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using Recruiting.Shared.DTOs;
using Recruiting.Shared.Enums;

namespace Recruiting.Client.Components.Dialogs;

public partial class CreateVacancyDialog
{
    [CascadingParameter] private IMudDialogInstance MudDialog { get; set; } = null!;
    [Parameter] public ReferenceDataDTO? References { get; set; }

    private bool _isLoading = true;
    private bool _isSaving = false;
    private ReferenceDataDTO? _references;

    private VacancyFormModel _model = new();

    private int? _selectedSkillToAdd;
    private bool _isSkillRequired;
    private record SelectedSkillItem(int SkillId, string SkillName, bool IsRequired);
    private List<SelectedSkillItem> _selectedSkills = new();

    public IReadOnlyList<DictionaryDTO> Cities => _references?.Cities ?? (IReadOnlyList<DictionaryDTO>)Array.Empty<DictionaryDTO>();
    public IReadOnlyList<DictionaryDTO> Educations => _references?.Educations ?? (IReadOnlyList<DictionaryDTO>)Array.Empty<DictionaryDTO>();
    public IEnumerable<DictionaryDTO> AvailableSkills =>
        (_references?.Skills ?? new List<DictionaryDTO>())
        .Where(s => !_selectedSkills.Any(sel => sel.SkillId == s.Id));

    public class VacancyFormModel
    {
        [Required(ErrorMessage = "Укажите название вакансии")]
        [StringLength(200, MinimumLength = 3, ErrorMessage = "Длина названия от 3 до 200 символов")]
        public string Title { get; set; } = "";
        public string? Description { get; set; }
        public int? CityId { get; set; }
        public int? EducationId { get; set; }
        public int? SalaryFrom { get; set; }
        public int? SalaryTo { get; set; }
        public int? ExperienceYears { get; set; }
    }

    protected override async Task OnInitializedAsync()
    {
        try
        {
            _references = References ?? await DictionaryService.GetBootstrapAsync();
        }
        catch (Exception ex)
        {
            Snackbar.Add($"Ошибка загрузки справочников: {ex.Message}", Severity.Error);
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void AddSkill()
    {
        if (!_selectedSkillToAdd.HasValue) return;

        var skill = _references?.Skills?.FirstOrDefault(s => s.Id == _selectedSkillToAdd.Value);
        if (skill != null && !_selectedSkills.Any(s => s.SkillId == skill.Id))
        {
            _selectedSkills.Add(new SelectedSkillItem(skill.Id, skill.Name, _isSkillRequired));
            _selectedSkillToAdd = null;
            _isSkillRequired = false;
        }
    }

    private void RemoveSkill(int skillId) => _selectedSkills.RemoveAll(s => s.SkillId == skillId);

    private async Task SaveVacancyAsync(bool isDraft)
    {
        if (string.IsNullOrWhiteSpace(_model.Title) || _model.Title.Trim().Length < 3)
        {
            Snackbar.Add("Введите название вакансии (минимум 3 символа)", Severity.Warning);
            return;
        }

        if (_model.SalaryFrom.HasValue && _model.SalaryTo.HasValue && _model.SalaryFrom > _model.SalaryTo)
        {
            Snackbar.Add("Зарплата «От» не может превышать «До»", Severity.Warning);
            return;
        }

        _isSaving = true;
        try
        {
            var activeStatus = _references?.VacancyStatuses?.FirstOrDefault(s => s.Name.Contains("Активн", StringComparison.OrdinalIgnoreCase))?.Id
                               ?? (int)VacancyStatusEnum.Active;
            var draftStatus = _references?.VacancyStatuses?.FirstOrDefault(s => s.Name.Contains("Чернов", StringComparison.OrdinalIgnoreCase))?.Id
                              ?? (int)VacancyStatusEnum.Draft;

            var statusId = isDraft ? draftStatus : activeStatus;

            var sourceId = _references?.Sources?.FirstOrDefault(s => s.Name.Contains("Ручн", StringComparison.OrdinalIgnoreCase))?.Id
                           ?? (int)SourceEnum.Manual;

            var skillsRequest = _selectedSkills
                .Select(s => new VacancySkillRequest(s.SkillId, s.IsRequired))
                .ToList();

            var request = new CreateVacancyRequest(
                Title: _model.Title.Trim(),
                Description: _model.Description,
                VacancyStatusId: statusId,
                CityId: _model.CityId,
                SourceId: sourceId,
                SalaryFrom: _model.SalaryFrom,
                SalaryTo: _model.SalaryTo,
                ExperienceYears: _model.ExperienceYears,
                EducationId: _model.EducationId,
                Skills: skillsRequest);

            var (success, error, createdId) = await VacancyService.CreateVacancyAsync(request);

            if (success && createdId.HasValue)
            {
                Snackbar.Add("Вакансия успешно создана!", Severity.Success);
                MudDialog.Close(DialogResult.Ok(createdId.Value));
            }
            else
            {
                Snackbar.Add(error ?? "Не удалось сохранить вакансию", Severity.Error);
            }
        }
        catch (Exception ex)
        {
            Snackbar.Add($"Ошибка при сохранении: {ex.Message}", Severity.Error);
        }
        finally
        {
            _isSaving = false;
        }
    }

    private void Cancel() => MudDialog.Cancel();
}
