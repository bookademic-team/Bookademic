using System.Security.Claims;

namespace Bookademic.SharedKernel.Security;

public static class ClaimsPrincipalExtensions
{
    /// <summary>The caller's user id from the "sub" claim (ADR-0002, MapInboundClaims = false).</summary>
    public static Guid GetUserId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue("sub"), out var id)
            ? id
            : throw new InvalidOperationException("The token has no valid 'sub' claim.");

    public static string? GetRole(this ClaimsPrincipal user) => user.FindFirstValue("role");
}
