using Microsoft.AspNetCore.Components;
using MudBlazor;
using Recruiting.Client.Interfaces;
using System;
using System.ComponentModel.DataAnnotations;
using System.Threading.Tasks;

namespace Recruiting.Client.Components.Pages
{
    public partial class Login
    {
        [Inject]
        private IAuthServiceClient AuthClient { get; set; } = default!;

        [Inject]
        private NavigationManager Navigation { get; set; } = default!;

        [Inject]
        private ISnackbar Snackbar { get; set; } = default!;

        [Inject]
        private IHhServiceClient HhClient { get; set; } = default!;

        private LoginViewModel loginModel = new();
        private string? errorMessage;
        private bool isLoading = false;

        protected override void OnInitialized()
        {
            var uri = Navigation.ToAbsoluteUri(Navigation.Uri);
            if (uri.Query.Contains("hh=error", StringComparison.OrdinalIgnoreCase))
            {
                errorMessage = "Не удалось выполнить вход через hh.ru";
            }
        }

        private async Task HandleHhLoginAsync()
        {
            errorMessage = null;
            var (url, error) = await HhClient.GetOAuthLoginUrlAsync();
            if (string.IsNullOrWhiteSpace(url))
            {
                errorMessage = error ?? "OAuth hh.ru не настроен";
                return;
            }
            Navigation.NavigateTo(url, forceLoad: true);
        }

        private async Task HandleLogin()
        {
            errorMessage = null;
            isLoading = true;

            try
            {
                var (success, error) = await AuthClient.LoginAsync(loginModel.Email, loginModel.Password);
                if (success)
                {
                    Snackbar.Add("Добро пожаловать в систему!", Severity.Success);
                    var profile = await AuthClient.GetProfileAsync();
                    AuthClient.NotifyAvatarChanged(profile?.AvatarUrl);


                    Navigation.NavigateTo(string.Equals(profile?.RoleName, "Admin", StringComparison.OrdinalIgnoreCase) ? "/admin" : "/workspace");
                }
                else
                {
                    errorMessage = error ?? "Неверный логин или пароль";
                }
            }
            catch (Exception ex)
            {
                errorMessage = "Ошибка подключения: " + ex.Message;
            }
            finally
            {
                isLoading = false;
            }
        }

        public class LoginViewModel
        {
            [Required(ErrorMessage = "Введите email")]
            [EmailAddress(ErrorMessage = "Некорректный email")]
            public string Email { get; set; } = string.Empty;

            [Required(ErrorMessage = "Введите пароль")]
            public string Password { get; set; } = string.Empty;
        }
    }
}
