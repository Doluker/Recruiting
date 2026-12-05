using System.Security.Claims;
using Recruiting.Interfaces;

namespace Recruiting.Services;

public class CurrentUserService(IHttpContextAccessor httpContextAccessor) : ICurrentUserService
{
    private ClaimsPrincipal? User => httpContextAccessor.HttpContext?.User;

    public int? UserId =>
        int.TryParse(User?.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;

    public bool IsAdmin =>
        User?.FindFirst(ClaimTypes.Role)?.Value == "Admin";
}
