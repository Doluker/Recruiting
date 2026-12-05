using Microsoft.AspNetCore.Components.Authorization;
using Recruiting.Client.Interfaces;
using Recruiting.Shared.DTOs;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Recruiting.Client.Services
{
    public class AuthServiceClient : IAuthServiceClient
    {
        private readonly HttpClient _http;
        private readonly CustomAuthStateProvider _authStateProvider;
        public AuthServiceClient(HttpClient http, AuthenticationStateProvider authStateProvider)
        {
            _http = http;
            _authStateProvider = (CustomAuthStateProvider)authStateProvider;
        }

        public async Task<(bool Success, string? Error)> LoginAsync(string email, string password)
        {
            try
            {
                var response = await _http.PostAsJsonAsync("api/auth/login", new LoginRequest(email, password));
                if (response.IsSuccessStatusCode)
                {
                    var user = await response.Content.ReadFromJsonAsync<UserDTO>();
                    if (user != null)
                    {
                        _authStateProvider.NotifyUserLogin(user);
                        return (true, null);
                    }
                }
                return (false, await ApiResponseHelper.ReadErrorMessageAsync(response, "Неверный логин или пароль"));
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        public async Task<(bool Success, string? Error)> RegisterAsync(string email, string userName, string password)
        {
            try
            {
                var response = await _http.PostAsJsonAsync("api/auth/register", new RegisterRequest(email, userName, password));
                if (response.IsSuccessStatusCode)
                {
                    var user = await response.Content.ReadFromJsonAsync<UserDTO>();
                    if (user != null)
                    {
                        _authStateProvider.NotifyUserLogin(user);
                        return (true, null);
                    }
                }
                return (false, await ApiResponseHelper.ReadErrorMessageAsync(response, "Ошибка регистрации"));
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        public async Task LogoutAsync()
        {
            try
            {
                await _http.PostAsync("api/auth/logout", null);
            }
            finally
            {
                _authStateProvider.NotifyUserLogout();
            }
        }

        public async Task<List<UserProfileDTO>?> GetAllUsersAsync()
        {
            try
            {
                return await _http.GetFromJsonAsync<List<UserProfileDTO>>("api/auth/users");
            }
            catch
            {
                return null;
            }
        }

        public async Task<bool> ChangeUserRoleAsync(int userId, int roleId)
        {
            try
            {
                var response = await _http.PutAsync($"api/auth/users/{userId}/role?roleId={roleId}", null);
                return response.IsSuccessStatusCode;
            }
            catch
            {
                return false;
            }
        }

        public async Task<(bool Success, string? Error)> ChangePasswordAsync(ChangePasswordRequest request)
        {
            try
            {
                var response = await _http.PostAsJsonAsync("api/auth/change-password", request);
                if (response.IsSuccessStatusCode) return (true, null);
                return (false, await ApiResponseHelper.ReadErrorMessageAsync(response, "Ошибка смены пароля"));
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        public async Task<UserProfileDTO?> GetProfileAsync()
        {
            try
            {
                return await _http.GetFromJsonAsync<UserProfileDTO>("api/auth/me");
            }
            catch
            {
                return null;
            }
        }

        public async Task<(bool Success, string? Error)> UploadAvatarAsync(Microsoft.AspNetCore.Components.Forms.IBrowserFile file)
        {
            try
            {
                using var content = new MultipartFormDataContent();
                var stream = file.OpenReadStream(5 * 1024 * 1024);
                var fileContent = new StreamContent(stream);
                var mediaType = string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType;
                fileContent.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
                content.Add(fileContent, "file", file.Name);

                var response = await _http.PostAsync("api/auth/avatar", content);
                if (response.IsSuccessStatusCode) return (true, null);
                return (false, await ApiResponseHelper.ReadErrorMessageAsync(response, "Ошибка загрузки аватарки"));
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        public event Action<string?>? OnAvatarChanged;
        public void NotifyAvatarChanged(string? avatarUrl) => OnAvatarChanged?.Invoke(avatarUrl);

        public async Task<bool> DeleteAvatarAsync()
        {
            try
            {
                var response = await _http.DeleteAsync("api/auth/avatar");
                return response.IsSuccessStatusCode;
            }
            catch
            {
                return false;
            }
        }
    }
}
