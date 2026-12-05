using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Routing;
using MudBlazor;
using System.Threading.Tasks;

namespace Recruiting.Client.Components.Layout
{
    public partial class MainLayout : IDisposable
    {
        [CascadingParameter] private Task<AuthenticationState>? AuthStateTask { get; set; }

        private bool _profileMenuOpen = false;
        private bool _mobileMenuOpen = false;
        private string? _avatarUrl;
        private long _avatarVersion = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        private string? CurrentBreadcrumbTitle
        {
            get
            {
                var path = Navigation.ToBaseRelativePath(Navigation.Uri).Split('?', '#')[0].Trim('/').ToLowerInvariant();
                return path switch
                {
                    "workspace" => "Отклики",
                    "admin" => "Администрирование",
                    "settings" => "Настройки аккаунта",
                    "profile" => "Профиль",
                    _ => null
                };
            }
        }

        protected override async Task OnInitializedAsync()
        {
            AuthClient.OnAvatarChanged += HandleAvatarChanged;
            Navigation.LocationChanged += HandleLocationChanged;
            if (AuthStateTask != null)
            {
                var authState = await AuthStateTask;
                if (authState.User.Identity?.IsAuthenticated == true)
                {
                    await LoadAvatarAsync();
                }
            }
        }

        private void HandleLocationChanged(object? sender, LocationChangedEventArgs e)
        {
            _profileMenuOpen = false;
            _mobileMenuOpen = false;
            InvokeAsync(StateHasChanged);
        }

        private async Task LoadAvatarAsync()
        {
            try
            {
                var profile = await AuthClient.GetProfileAsync();
                _avatarUrl = profile?.AvatarUrl;
            }
            catch
            {
                // Ignore if profile fetch fails
            }
        }

        private void HandleAvatarChanged(string? avatarUrl)
        {
            _avatarUrl = avatarUrl;
            _avatarVersion = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            InvokeAsync(StateHasChanged);
        }

        private string GetAvatarSrc() =>
            string.IsNullOrEmpty(_avatarUrl) ? string.Empty : $"{_avatarUrl}?v={_avatarVersion}";

        private static string GetUserInitial(string? name) =>
            !string.IsNullOrEmpty(name) ? name[..1].ToUpperInvariant() : "U";

        public void Dispose()
        {
            AuthClient.OnAvatarChanged -= HandleAvatarChanged;
            Navigation.LocationChanged -= HandleLocationChanged;
        }

        private void ToggleProfileMenu()
        {
            _mobileMenuOpen = false;
            _profileMenuOpen = !_profileMenuOpen;
        }

        private void CloseProfileMenu() => _profileMenuOpen = false;

        private void ToggleMobileMenu()
        {
            _profileMenuOpen = false;
            _mobileMenuOpen = !_mobileMenuOpen;
        }

        private void CloseMobileMenu() => _mobileMenuOpen = false;

        private async Task HandleLogout()
        {
            _profileMenuOpen = false;
            await AuthClient.LogoutAsync();
            _avatarUrl = null;
            Snackbar.Add("Вы вышли из системы", Severity.Info);
            Navigation.NavigateTo("/");
        }

        private readonly MudTheme _theme = new()
        {
            PaletteLight = new PaletteLight
            {
                Primary = "#1E293B",
                Secondary = "#5A7569",
                Tertiary = "#C28163",
                Background = "#EEF2F6",
                Surface = "#FFFFFF",
                AppbarBackground = "#FFFFFF",
                AppbarText = "#1E293B",
                DrawerBackground = "#FFFFFF",
                DrawerText = "#1E293B",
                TextPrimary = "#1E293B",
                TextSecondary = "#64748B",
                LinesDefault = "#D8DFE7",
                TableLines = "#D8DFE7",
                Divider = "#D8DFE7",
                Success = "#5A7569",
                Warning = "#C28163",
                Error = "#EF4444",
                Info = "#1E293B"
            },
            LayoutProperties = new LayoutProperties
            {
                DefaultBorderRadius = "8px"
            },
            Typography = new Typography
            {
                Default = new DefaultTypography
                {
                    FontFamily = new[] { "Inter", "-apple-system", "BlinkMacSystemFont", "Segoe UI", "Roboto", "sans-serif" }
                }
            }
        };
    }
}
