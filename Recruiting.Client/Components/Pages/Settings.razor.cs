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
            Snackbar.Add($"РќРµ СѓРґР°Р»РѕСЃСЊ Р·Р°РіСЂСѓР·РёС‚СЊ РЅР°СЃС‚СЂРѕР№РєРё: {ex.Message}", Severity.Error);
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
            _hhTokenInput = string.Empty;
            _showToken = false;
            Snackbar.Add("РўРѕРєРµРЅ hh.ru Р·Р°С€РёС„СЂРѕРІР°РЅ Рё СЃРѕС…СЂР°РЅС‘РЅ", Severity.Success);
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
                Snackbar.Add(err ?? "РћС€РёР±РєР° СѓРґР°Р»РµРЅРёСЏ", Severity.Error);
                return;
            }

            _settings = await SettingsClient.GetSettingsAsync();
            Snackbar.Add("РўРѕРєРµРЅ hh.ru СѓРґР°Р»С‘РЅ", Severity.Info);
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
            Snackbar.Add("РќРѕРІС‹Р№ РїР°СЂРѕР»СЊ Рё РїРѕРґС‚РІРµСЂР¶РґРµРЅРёРµ РЅРµ СЃРѕРІРїР°РґР°СЋС‚", Severity.Warning);
            return;
        }

        _isChangingPassword = true;
        try
        {
            var (success, err) = await AuthClient.ChangePasswordAsync(new ChangePasswordRequest(_oldPassword, _newPassword));
            if (!success)
            {
                Snackbar.Add(err ?? "РќРµ СѓРґР°Р»РѕСЃСЊ РёР·РјРµРЅРёС‚СЊ РїР°СЂРѕР»СЊ", Severity.Error);
                return;
            }

            _oldPassword = string.Empty;
            _newPassword = string.Empty;
            _confirmPassword = string.Empty;
            Snackbar.Add("РџР°СЂРѕР»СЊ СѓСЃРїРµС€РЅРѕ РёР·РјРµРЅС‘РЅ", Severity.Success);
        }
        finally
        {
            _isChangingPassword = false;
        }
    }
}
