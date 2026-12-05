using Microsoft.OpenApi;

namespace RegistrationCoreService.Extensions;

public static class SwaggerExtension
{
    private const string KeycloakSchemeName = "Keycloak";

    public static void AddCustomSwagger(this WebApplicationBuilder builder)
    {
        var keycloakAuthority = GetKeycloakAuthority(builder.Configuration);

        builder.Services.AddEndpointsApiExplorer();
        builder.Services.AddSwaggerGen(options =>
        {
            options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Name = "Authorization",
                Description = "JWT access token in the format: Bearer {your_token}",
                Type = SecuritySchemeType.Http,
                Scheme = "Bearer",
                BearerFormat = "JWT",
                In = ParameterLocation.Header
            });

            options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference("Bearer", document)] = []
            });

            if (keycloakAuthority is not null)
            {
                options.AddSecurityDefinition(KeycloakSchemeName, CreateOAuth2Scheme(keycloakAuthority));
                options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
                {
                    [new OpenApiSecuritySchemeReference(KeycloakSchemeName, document)] = []
                });
            }
        });
    }

    public static void AddCustomScalar(this WebApplicationBuilder builder)
    {
        var keycloakAuthority = GetKeycloakAuthority(builder.Configuration);

        builder.Services.AddOpenApi(options =>
        {
            options.AddDocumentTransformer((document, _, _) =>
            {
                document.Components ??= new();

                document.Components.SecuritySchemes = new Dictionary<string, IOpenApiSecurityScheme>
                {
                    ["Bearer"] = new OpenApiSecurityScheme
                    {
                        Type = SecuritySchemeType.Http,
                        Scheme = "bearer",
                        BearerFormat = "JWT",
                        In = ParameterLocation.Header,
                        Description = "JWT access token in the format: Bearer {your_token}"
                    }
                };

                if (keycloakAuthority is not null)
                {
                    document.Components.SecuritySchemes[KeycloakSchemeName] =
                        CreateOAuth2Scheme(keycloakAuthority);
                }

                var security = new List<OpenApiSecurityRequirement>
                {
                    new()
                    {
                        [new OpenApiSecuritySchemeReference("Bearer", document)] = []
                    }
                };

                if (keycloakAuthority is not null)
                {
                    security.Add(new OpenApiSecurityRequirement
                    {
                        [new OpenApiSecuritySchemeReference(KeycloakSchemeName, document)] = []
                    });
                }

                document.Security = security;

                return Task.CompletedTask;
            });
        });
    }

    public static string? GetKeycloakAuthority(IConfiguration configuration)
    {
        var authority = configuration["Keycloak:Authority"]?.TrimEnd('/');

        return configuration.GetValue("Keycloak:Enabled", false) && !string.IsNullOrWhiteSpace(authority)
            ? authority
            : null;
    }

    private static OpenApiSecurityScheme CreateOAuth2Scheme(string authority)
    {
        return new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.OAuth2,
            Description = "Keycloak (Authorization Code + PKCE)",
            Flows = new OpenApiOAuthFlows
            {
                AuthorizationCode = new OpenApiOAuthFlow
                {
                    AuthorizationUrl = new Uri($"{authority}/protocol/openid-connect/auth"),
                    TokenUrl = new Uri($"{authority}/protocol/openid-connect/token"),
                    Scopes = new Dictionary<string, string>
                    {
                        ["openid"] = "OpenID Connect",
                        ["profile"] = "User profile",
                        ["email"] = "Email address"
                    }
                }
            }
        };
    }
}
