using System.Text.Json.Serialization;
using ApprovalService.Endpoints;
using ApprovalService.Extensions;
using ApprovalService.Middlewares;
using ApprovalService.Repositories;
using ApprovalService.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddValidation();

builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.AddCustomSwagger();
builder.AddCustomScalar();
builder.AddCustomSerilog();

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddScoped<IApprovalRequestRepository, ApprovalRequestRepository>();
builder.Services.AddScoped<IApprovalRequestService, ApprovalRequestService>();

builder.Services.AddHttpClient<IUserRepositoryClient, UserRepositoryClient>(client =>
{
    var baseUrl = builder.Configuration["UsersService:BaseUrl"]
        ?? throw new InvalidOperationException("UsersService:BaseUrl is not configured.");

    client.BaseAddress = new Uri(baseUrl);
    client.Timeout = TimeSpan.FromSeconds(10);
});

builder.AddCustomAuthentication();

builder.Services.AddHttpContextAccessor();
builder.Services.AddMemoryCache();
builder.Services.AddScoped<IClaimsTransformation, KeycloakClaimsTransformation>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Startup");
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

    try
    {
        logger.LogInformation("Applying database migrations...");
        db.Database.Migrate();
        logger.LogInformation("Database migrations applied");
    }
    catch (Exception exception)
    {
        logger.LogCritical(exception, "Database migration failed, application cannot start");
        throw;
    }
}

app.UseCustomSerilog();
app.UseMiddleware<ExceptionHandlingMiddleware>();

app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "Approval Service API v1");
        options.RoutePrefix = "swagger";
        options.OAuthClientId(builder.Configuration["Keycloak:SwaggerClientId"] ?? "dotnet-practice-swagger");
        options.OAuthUsePkce();
        options.OAuthScopes("openid", "profile", "email");
    });

    app.MapOpenApi();
    app.MapScalarApiReference(options =>
    {
        options.WithTitle("Approval Service API");

        var keycloakAuthority = SwaggerExtension.GetKeycloakAuthority(builder.Configuration);
        if (keycloakAuthority is not null)
        {
            options.AddAuthorizationCodeFlow("Keycloak", flow =>
            {
                flow.ClientId = builder.Configuration["Keycloak:SwaggerClientId"] ?? "dotnet-practice-swagger";
                flow.AuthorizationUrl = $"{keycloakAuthority}/protocol/openid-connect/auth";
                flow.TokenUrl = $"{keycloakAuthority}/protocol/openid-connect/token";
                flow.Pkce = Pkce.Sha256;
                flow.SelectedScopes = new[] { "openid", "profile", "email" };
                flow.RedirectUri = builder.Configuration["Keycloak:ScalarRedirectUri"];
            });
        }
    });

    app.MapGet("/", () => Results.Redirect("/scalar"));
}
else
{
    app.MapGet("/", () => Results.Ok(new { service = "ApprovalService", status = "ok" }));
}

app.MapApprovalRequestEndpoints();

app.Run();
