using Recruiting.Shared.DTOs;

namespace Recruiting.Interfaces
{
    public interface IAuthService
    {
        Task<(bool Success, string? Error, UserDTO? User)> RegisterAsync(RegisterRequest request);
        Task<(bool Success, string? Error, UserDTO? User)> LoginAsync(LoginRequest request);
        Task LogoutAsync();
        Task<UserProfileDTO?> GetCurrentUserProfileAsync();
        Task<(bool Success, string? Error)> ChangePasswordAsync(ChangePasswordRequest request);
        Task<(bool Success, string? Error, string? AvatarUrl)> UploadAvatarAsync(IFormFile file, CancellationToken ct = default);
        Task<(Stream? Stream, string ContentType)?> GetAvatarAsync(int userId, CancellationToken ct = default);
        Task<bool> DeleteAvatarAsync(CancellationToken ct = default);
    }
}
