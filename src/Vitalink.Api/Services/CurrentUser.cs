using System.Security.Claims;
using Vitalink.Application.Common;

namespace Vitalink.Api.Services;

/// <summary>Reads the caller from the JWT claims. Registered scoped per request.</summary>
public class CurrentUser : ICurrentUser
{
    public int UserId { get; }
    public string Role { get; } = "";
    public bool IsAuthenticated { get; }

    public CurrentUser(IHttpContextAccessor accessor)
    {
        var user = accessor.HttpContext?.User;
        IsAuthenticated = user?.Identity?.IsAuthenticated == true;
        if (IsAuthenticated && user != null)
        {
            UserId = int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub"), out var id) ? id : 0;
            Role = user.FindFirstValue(ClaimTypes.Role) ?? "";
        }
    }
}
