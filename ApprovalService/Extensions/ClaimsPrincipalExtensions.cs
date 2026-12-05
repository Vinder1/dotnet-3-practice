using System.Security.Claims;
using ApprovalService.Services;

namespace ApprovalService.Extensions;

public static class ClaimsPrincipalExtensions
{
    public static int GetUserId(this ClaimsPrincipal principal)
    {
        var value = principal.FindFirstValue(KeycloakClaimsTransformation.LocalUserIdClaim)
            ?? principal.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? principal.FindFirstValue("sub");

        if (int.TryParse(value, out var userId))
        {
            return userId;
        }

        throw new UnauthorizedAccessException("The access token does not contain a valid user identifier.");
    }
}
