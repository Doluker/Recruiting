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
    [Inject] private IResumeServiceClient ResumeClient { get; set; } = default!;
    [Inject] private IUserSettingsServiceClient SettingsClient { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;

    private bool _isLoading = true;
    private UserProfileDTO? _profile;
    private ResumeQueueStatsDTO? _queueStats;
    private List<VacancyDTO> _recentVacancies = new();
    private int _vacanciesCount;
    private bool _hasHhToken;
    private long _avatarVersion = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    protected override async Task OnInitializedAsync()
    {
        try
        {
            var profileTask = AuthClient.GetProfileAsync();
            var vacanciesTask = VacancyClient.GetVacanciesAsync(new VacancyFilter { PageSize = 5 });
            var statsTask = ResumeClient.GetQueueStatsAsync();
            var settingsTask = SettingsClient.GetSettingsAsync();

            await Task.WhenAll(profileTask, vacanciesTask, statsTask, settingsTask);

            _profile = profileTask.Result;
            _vacanciesCount = vacanciesTask.Result?.Total ?? 0;
            _recentVacancies = vacanciesTask.Result?.Items ?? new List<VacancyDTO>();
            _queueStats = statsTask.Result;
            _hasHhToken = settingsTask.Result?.HasHhToken ?? false;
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
