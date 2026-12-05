#nullable enable
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using MudBlazor;
using Recruiting.Client.Interfaces;
using Recruiting.Shared.DTOs;

namespace Recruiting.Client.Components.Pages;

public partial class Profile
{
    [Inject] private IAuthServiceClient AuthClient { get; set; } = default!;
    [Inject] private IVacancyServiceClient VacancyClient { get; set; } = default!;
    [Inject] private ICandidateServiceClient CandidateClient { get; set; } = default!;
    [Inject] private IResumeServiceClient ResumeClient { get; set; } = default!;
    [Inject] private IUserSettingsServiceClient SettingsClient { get; set; } = default!;
    [Inject] private IDictionaryServiceClient DictionaryClient { get; set; } = default!;
    [Inject] private IActivityLogServiceClient ActivityLogClient { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;

    private bool _isLoading = true;
    private UserProfileDTO? _profile;
    private ResumeQueueStatsDTO? _queueStats;
    private List<VacancyDTO> _recentVacancies = new();
    private List<ActivityLogDTO> _recentLogs = new();
    private int _vacanciesCount;
    private int _candidatesCount;
    private int _usersCount;
    private int _skillsCount;
    private int _citiesCount;
    private int _positionsCount;
    private bool _hasHhToken;
    private long _avatarVersion = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    private bool IsAdmin => string.Equals(_profile?.RoleName, "Admin", StringComparison.OrdinalIgnoreCase);

    protected override async Task OnInitializedAsync()
    {
        try
        {
            _profile = await AuthClient.GetProfileAsync();
            if (_profile == null)
                return;

            if (IsAdmin)
            {
                var vacTask = VacancyClient.GetVacanciesAsync(new VacancyFilter { PageSize = 1 });
                var candTask = CandidateClient.GetCandidatesAsync(new CandidateFilter { PageSize = 1 });
                var statsTask = ResumeClient.GetQueueStatsAsync();
                var dictTask = DictionaryClient.GetBootstrapAsync();
                var usersTask = AuthClient.GetAllUsersAsync();
                var logsTask = ActivityLogClient.GetLogsAsync(1, 6);

                await Task.WhenAll(vacTask, candTask, statsTask, dictTask, usersTask, logsTask);

                _vacanciesCount = vacTask.Result?.Total ?? 0;
                _candidatesCount = candTask.Result?.Total ?? 0;
                _queueStats = statsTask.Result;
                _skillsCount = dictTask.Result?.Skills?.Count ?? 0;
                _citiesCount = dictTask.Result?.Cities?.Count ?? 0;
                _positionsCount = dictTask.Result?.Positions?.Count ?? 0;
                _usersCount = usersTask.Result?.Count ?? 0;
                _recentLogs = logsTask.Result?.Items ?? new List<ActivityLogDTO>();
            }
            else
            {
                var vacanciesTask = VacancyClient.GetVacanciesAsync(new VacancyFilter { PageSize = 5 });
                var statsTask = ResumeClient.GetQueueStatsAsync();
                var settingsTask = SettingsClient.GetSettingsAsync();

                await Task.WhenAll(vacanciesTask, statsTask, settingsTask);

                _vacanciesCount = vacanciesTask.Result?.Total ?? 0;
                _recentVacancies = vacanciesTask.Result?.Items ?? new List<VacancyDTO>();
                _queueStats = statsTask.Result;
                _hasHhToken = settingsTask.Result?.HasHhToken ?? false;
            }
        }
        catch (Exception ex)
        {
            Snackbar.Add($"Ошибка загрузки профиля: {ex.Message}", Severity.Error);
        }
        finally
        {
            _isLoading = false;
        }
    }

    private int GetParseSuccessRate()
    {
        var total = _queueStats?.TotalFiles ?? 0;
        if (total == 0) return 100;
        var completed = _queueStats?.CompletedCount ?? 0;
        return (int)Math.Round((double)completed / total * 100);
    }

    private bool _isDeletingAvatar = false;

    private async Task DeleteAvatarAsync()
    {
        if (_profile == null || _isDeletingAvatar) return;
        _isDeletingAvatar = true;
        try
        {
            var ok = await AuthClient.DeleteAvatarAsync();
            if (ok)
            {
                _profile = _profile with { AvatarUrl = null };
                AuthClient.NotifyAvatarChanged(null);
                Snackbar.Add("Аватар удалён", Severity.Info);
            }
            else
            {
                Snackbar.Add("Не удалось удалить аватар", Severity.Error);
            }
        }
        finally
        {
            _isDeletingAvatar = false;
        }
    }

    private async Task OnAvatarSelected(InputFileChangeEventArgs e)
    {
        var file = e.File;
        if (file == null) return;

        if (file.Size > 5 * 1024 * 1024)
        {
            Snackbar.Add("Размер аватарки не должен превышать 5 МБ", Severity.Warning);
            return;
        }

        var (success, error) = await AuthClient.UploadAvatarAsync(file);
        if (!success)
        {
            Snackbar.Add(error ?? "Ошибка загрузки аватарки", Severity.Error);
            return;
        }

        _profile = await AuthClient.GetProfileAsync();
        _avatarVersion = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        AuthClient.NotifyAvatarChanged(_profile?.AvatarUrl);
        Snackbar.Add("Аватарка обновлена", Severity.Success);
    }
}
