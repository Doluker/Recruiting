using Recruiting.Shared.DTOs;

namespace Recruiting.Interfaces
{
    public interface IAuthService
    {
        Task<(bool Success, string? Error, UserDTO? User)> RegisterAsync(RegisterRequest request, CancellationToken ct = default);
        Task<(bool Success, string? Error, UserDTO? User)> LoginAsync(LoginRequest request, CancellationToken ct = default);
        Task LogoutAsync();
        Task<UserProfileDTO?> GetCurrentUserProfileAsync(CancellationToken ct = default);
        Task<(bool Success, string? Error)> ChangePasswordAsync(ChangePasswordRequest request, CancellationToken ct = default);
        Task<(bool Success, string? Error, string? AvatarUrl)> UploadAvatarAsync(IFormFile file, CancellationToken ct = default);
        Task<(Stream? Stream, string ContentType)?> GetAvatarAsync(int userId, CancellationToken ct = default);
        Task<bool> DeleteAvatarAsync(CancellationToken ct = default);
        Task<List<UserProfileDTO>> GetAllUsersAsync(CancellationToken ct = default);
        Task<(bool Success, string? Error)> ChangeUserRoleAsync(int userId, int roleId, CancellationToken ct = default);
    }
}
