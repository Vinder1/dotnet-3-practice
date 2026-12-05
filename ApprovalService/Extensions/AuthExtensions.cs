using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ApprovalService.Extensions;

public static class AuthExtensions
{
    private const string LocalScheme = "LocalJwt";
    private const string KeycloakScheme = "Keycloak";
    private const string SelectorScheme = "JwtSelector";

    private static readonly JsonWebTokenHandler TokenHandler = new();

    public static void AddCustomAuthentication(this WebApplicationBuilder builder)
    {
        var keycloakAuthority = builder.Configuration["Keycloak:Authority"]?.TrimEnd('/');
        var keycloakEnabled = builder.Configuration.GetValue("Keycloak:Enabled", false)
            && !string.IsNullOrWhiteSpace(keycloakAuthority);

        var authentication = builder.Services.AddAuthentication(options =>
        {
            options.DefaultScheme = keycloakEnabled ? SelectorScheme : LocalScheme;
            options.DefaultChallengeScheme = keycloakEnabled ? SelectorScheme : LocalScheme;
        });

        authentication.AddJwtBearer(LocalScheme, options =>
        {
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                ValidIssuer = builder.Configuration["Jwt:Issuer"],
                ValidAudience = builder.Configuration["Jwt:Audience"],
                IssuerSigningKey = new SymmetricSecurityKey(
                    Encoding.UTF8.GetBytes(
                        builder.Configuration["Jwt:Key"] ?? throw new Exception("Jwt:Key not configured")))
            };
        });

        if (keycloakEnabled)
        {
            AddKeycloak(authentication, builder, keycloakAuthority!);
        }

        builder.Services.AddAuthorization();
    }

    private static void AddKeycloak(
        AuthenticationBuilder authentication,
        WebApplicationBuilder builder,
        string authority)
    {
        var audience = builder.Configuration["Keycloak:Audience"];
        var metadataAddress = builder.Configuration["Keycloak:MetadataAddress"];
        var requireHttpsMetadata = builder.Configuration.GetValue("Keycloak:RequireHttpsMetadata", true);

        var keycloakIssuers = new List<string> { authority };
        keycloakIssuers.AddRange(
            builder.Configuration.GetSection("Keycloak:ValidIssuers").Get<string[]>() ?? []);
        keycloakIssuers = keycloakIssuers
            .Select(issuer => issuer.TrimEnd('/'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var audiences = string.IsNullOrWhiteSpace(audience)
            ? new List<string>()
            : new List<string> { audience };

        authentication.AddJwtBearer(KeycloakScheme, options =>
        {
            options.Authority = authority;
            options.RequireHttpsMetadata = requireHttpsMetadata;

            if (!string.IsNullOrWhiteSpace(metadataAddress))
            {
                options.MetadataAddress = metadataAddress;
            }

            options.MapInboundClaims = false;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuers = keycloakIssuers,
                ValidateAudience = audiences.Count > 0,
                ValidAudiences = audiences,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                NameClaimType = "preferred_username",
                RoleClaimType = "roles"
            };
        });

        authentication.AddPolicyScheme(SelectorScheme, SelectorScheme, options =>
        {
            options.ForwardDefaultSelector = context =>
            {
                var issuer = TryReadIssuer(GetBearerToken(context));

                return issuer is not null && keycloakIssuers.Contains(issuer.TrimEnd('/'), StringComparer.OrdinalIgnoreCase)
                    ? KeycloakScheme
                    : LocalScheme;
            };
        });
    }

    private static string? GetBearerToken(HttpContext context)
    {
        var header = context.Request.Headers.Authorization.ToString();

        return header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? header["Bearer ".Length..].Trim()
            : null;
    }

    private static string? TryReadIssuer(string? token)
    {
        if (string.IsNullOrWhiteSpace(token) || !TokenHandler.CanReadToken(token))
        {
            return null;
        }

        try
        {
            return TokenHandler.ReadJsonWebToken(token).Issuer;
        }
        catch
        {
            return null;
        }
    }
}
