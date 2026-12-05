using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Caching.Memory;

namespace ApprovalService.Services;

public sealed class KeycloakClaimsTransformation(
    IUserRepositoryClient userRepositoryClient,
    IHttpContextAccessor httpContextAccessor,
    IMemoryCache cache,
    ILogger<KeycloakClaimsTransformation> logger) : IClaimsTransformation
{
    public const string LocalUserIdClaim = "local_user_id";
    public const string LocalUsernameClaim = "local_username";
    public const string LocalEmailClaim = "local_email";

    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);

    public async Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true ||
            principal.HasClaim(claim => claim.Type == LocalUserIdClaim))
        {
            return principal;
        }

        // A local JWT already contains the numeric user id in NameIdentifier.
        if (int.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out _))
        {
            return principal;
        }

        var subject = principal.FindFirstValue("sub");
        if (string.IsNullOrWhiteSpace(subject))
        {
            return principal;
        }

        var token = GetBearerToken();
        if (string.IsNullOrWhiteSpace(token))
        {
            return principal;
        }

        var cacheKey = $"keycloak-local-user:{subject}";
        if (cache.TryGetValue(cacheKey, out User? cachedUser) && cachedUser is not null)
        {
            return AddLocalClaims(principal, cachedUser);
        }

        try
        {
            var user = await userRepositoryClient.GetCurrentUserAsync(token);
            if (user is null)
            {
                logger.LogWarning(
                    "Could not resolve local user for Keycloak subject {Subject}", subject);
                return principal;
            }

            cache.Set(cacheKey, user, CacheDuration);

            logger.LogDebug(
                "Mapped Keycloak subject {Subject} to local user {UserId}", subject, user.Id);

            return AddLocalClaims(principal, user);
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "Failed to map Keycloak subject {Subject} to a local user", subject);
            return principal;
        }
    }

    private string? GetBearerToken()
    {
        var header = httpContextAccessor.HttpContext?.Request.Headers.Authorization.ToString();

        return header is not null && header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? header["Bearer ".Length..].Trim()
            : null;
    }

    private static ClaimsPrincipal AddLocalClaims(ClaimsPrincipal principal, User user)
    {
        var source = principal.Identity as ClaimsIdentity;
        var identity = new ClaimsIdentity(
            principal.Claims,
            source?.AuthenticationType,
            source?.NameClaimType,
            source?.RoleClaimType);

        identity.AddClaim(new Claim(LocalUserIdClaim, user.Id.ToString(CultureInfo.InvariantCulture)));
        identity.AddClaim(new Claim(LocalUsernameClaim, user.Username));
        identity.AddClaim(new Claim(LocalEmailClaim, user.Email));

        return new ClaimsPrincipal(identity);
    }
}
