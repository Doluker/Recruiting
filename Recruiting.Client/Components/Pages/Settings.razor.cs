#nullable enable
using Microsoft.AspNetCore.Components;
using MudBlazor;
using Recruiting.Client.Interfaces;
using Recruiting.Shared.DTOs;

namespace Recruiting.Client.Components.Pages;

public partial class Settings
{
    [Inject] private IUserSettingsServiceClient SettingsClient { get; set; } = default!;
    [Inject] private IResumeServiceClient ResumeClient { get; set; } = default!;
    [Inject] private IAuthServiceClient AuthClient { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;

    private bool _isLoading = true;
    private bool _isSaving = false;
    private bool _isRefreshingStats = false;
    private bool _isChangingPassword = false;
    private bool _showToken = false;

    private UserSettingsDTO? _settings;
    private ResumeQueueStatsDTO? _queueStats;
    private string _hhTokenInput = string.Empty;

    private string _oldPassword = string.Empty;
    private string _newPassword = string.Empty;
    private string _confirmPassword = string.Empty;

    protected override async Task OnInitializedAsync()
    {
        await LoadAllAsync();
    }

    private async Task LoadAllAsync()
    {
        _isLoading = true;
        try
        {
            var settingsTask = SettingsClient.GetSettingsAsync();
            var statsTask = ResumeClient.GetQueueStatsAsync();
            await Task.WhenAll(settingsTask, statsTask);

            _settings = settingsTask.Result;
            _queueStats = statsTask.Result;
        }
        catch (Exception ex)
        {
            Snackbar.Add($"Не удалось загрузить настройки: {ex.Message}", Severity.Error);
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async Task RefreshStatsAsync()
    {
        _isRefreshingStats = true;
        try
        {
            _queueStats = await ResumeClient.GetQueueStatsAsync();
        }
        finally
        {
            _isRefreshingStats = false;
        }
    }

    private async Task SaveAsync()
    {
        if (string.IsNullOrWhiteSpace(_hhTokenInput)) return;

        _isSaving = true;
        try
        {
            var (data, err) = await SettingsClient.UpdateSettingsAsync(new UpdateUserSettingsRequest(_hhTokenInput.Trim()));
            if (err != null)
            {
                Snackbar.Add(err, Severity.Error);
                return;
            }

            _settings = data;
            _hhTokenInput = string.Empty;
            _showToken = false;
            Snackbar.Add("Токен hh.ru зашифрован и сохранён", Severity.Success);
        }
        finally
        {
            _isSaving = false;
        }
    }

    private async Task DeleteTokenAsync()
    {
        _isSaving = true;
        try
        {
            var (success, err) = await SettingsClient.DeleteHhTokenAsync();
            if (!success)
            {
                Snackbar.Add(err ?? "Ошибка удаления", Severity.Error);
                return;
            }

            _settings = await SettingsClient.GetSettingsAsync();
            Snackbar.Add("Токен hh.ru удалён", Severity.Info);
        }
        finally
        {
            _isSaving = false;
        }
    }

    private async Task ChangePasswordAsync()
    {
        if (_newPassword != _confirmPassword)
        {
            Snackbar.Add("Новый пароль и подтверждение не совпадают", Severity.Warning);
            return;
        }

        _isChangingPassword = true;
        try
        {
            var (success, err) = await AuthClient.ChangePasswordAsync(new ChangePasswordRequest(_oldPassword, _newPassword));
            if (!success)
            {
                Snackbar.Add(err ?? "Не удалось изменить пароль", Severity.Error);
                return;
            }

            _oldPassword = string.Empty;
            _newPassword = string.Empty;
            _confirmPassword = string.Empty;
            Snackbar.Add("Пароль успешно изменён", Severity.Success);
        }
        finally
        {
            _isChangingPassword = false;
        }
    }
}
