using System.Security.Claims;
using ApprovalService.Extensions;
using ApprovalService.Services;

namespace ApprovalService.Tests;

public class ClaimsPrincipalExtensionsTests
{
    private static ClaimsPrincipal Principal(params Claim[] claims)
        => new(new ClaimsIdentity(claims, "Test"));

    [Test]
    public async Task GetUserId_UsesMappedLocalUserIdFirst()
    {
        var principal = Principal(
            new Claim(KeycloakClaimsTransformation.LocalUserIdClaim, "42"),
            new Claim(ClaimTypes.NameIdentifier, "7"));

        await Assert.That(principal.GetUserId()).IsEqualTo(42);
    }

    [Test]
    public async Task GetUserId_FallsBackToNumericNameIdentifier()
    {
        var principal = Principal(new Claim(ClaimTypes.NameIdentifier, "7"));

        await Assert.That(principal.GetUserId()).IsEqualTo(7);
    }

    [Test]
    public async Task GetUserId_ThrowsWhenNoNumericIdentifier()
    {
        var principal = Principal(
            new Claim("sub", "712d4513-ce30-4af7-9fb1-4bcdf3e8b4f4"));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
        {
            principal.GetUserId();
            return Task.CompletedTask;
        });
    }
}
