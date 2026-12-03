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
    [Inject] private IHhServiceClient HhClient { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;

    private bool _isLoading = true;
    private bool _isSaving = false;
    private bool _isSyncingHh = false;
    private bool _isCheckingHh = false;

    private bool _isChangingPassword = false;

    private UserSettingsDTO? _settings;
    private ResumeQueueStatsDTO? _queueStats;
    private HhStatusDTO? _hhStatus;
    private string _hhTokenInput = string.Empty;

    private string _oldPassword = string.Empty;
    private string _newPassword = string.Empty;
    private string _confirmPassword = string.Empty;

    protected override async Task OnInitializedAsync()
    {
        await LoadAllAsync();
        var uri = Navigation.ToAbsoluteUri(Navigation.Uri);
        if (uri.Query.Contains("hh=connected", StringComparison.OrdinalIgnoreCase))
        {
            Snackbar.Add("Аккаунт hh.ru успешно подключён через OAuth!", Severity.Success);
            await CheckHhStatusAsync();
        }
        else if (uri.Query.Contains("hh=error", StringComparison.OrdinalIgnoreCase))
        {
            Snackbar.Add("Не удалось завершить OAuth-авторизацию hh.ru", Severity.Error);
        }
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
            _hhStatus = null;
            _hhTokenInput = string.Empty;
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
            _hhStatus = null;
            Snackbar.Add("Токен hh.ru удалён", Severity.Info);
        }
        finally
        {
            _isSaving = false;
        }
    }

    private async Task ConnectHhOAuthAsync()
    {
        var (url, error) = await HhClient.GetOAuthUrlAsync();
        if (string.IsNullOrWhiteSpace(url))
        {
            Snackbar.Add(error ?? "OAuth hh.ru не настроен на сервере", Severity.Warning);
            return;
        }
        Navigation.NavigateTo(url, forceLoad: true);
    }

    private async Task CheckHhStatusAsync()
    {
        _isCheckingHh = true;
        try
        {
            _hhStatus = await HhClient.GetStatusAsync();
            if (_hhStatus?.IsValid == true)
            {
                Snackbar.Add($"Подключено: {_hhStatus.EmployerName ?? _hhStatus.AccountName ?? "hh.ru"}", Severity.Success);
            }
            else
            {
                Snackbar.Add(_hhStatus?.Error ?? "Токен hh.ru недействителен", Severity.Warning);
            }
        }
        finally
        {
            _isCheckingHh = false;
        }
    }

    private async Task SyncHhAsync()
    {
        _isSyncingHh = true;
        try
        {
            var (result, err) = await HhClient.SyncAsync();
            if (err != null)
            {
                Snackbar.Add(err, Severity.Error);
                return;
            }
            if (result != null)
            {
                Snackbar.Add(result.Message, Severity.Success);
            }
        }
        finally
        {
            _isSyncingHh = false;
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
