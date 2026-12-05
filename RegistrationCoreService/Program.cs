using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using OllamaSharp;
using RegistrationCoreService.Extensions;
using RegistrationCoreService.Middlewares;
using RegistrationCoreService.Models;
using RegistrationCoreService.Repositories;
using RegistrationCoreService.Services;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();

builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.Configure<Microsoft.AspNetCore.Mvc.JsonOptions>(options =>
    options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.AddCustomSwagger();
builder.AddCustomScalar();
builder.AddCustomSerilog();

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<IUserService, UserService>();
builder.Services.AddScoped<ITokenService, TokenService>();
builder.Services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();

builder.Services.AddHttpClient<IApprovalServiceClient, ApprovalServiceClient>(client =>
{
    var baseUrl = builder.Configuration["ApprovalService:BaseUrl"]
        ?? throw new InvalidOperationException("ApprovalService:BaseUrl is not configured.");

    client.BaseAddress = new Uri(baseUrl);
    client.Timeout = TimeSpan.FromSeconds(10);
});

var ollama = builder.Configuration.GetSection("Ollama");
var ollamaUri = new Uri(ollama["BaseUrl"] ?? "http://localhost:11434");
var defaultModel = ollama["Model"] ?? "qwen3.5:9b";
builder.Services.AddChatClient(new OllamaApiClient(ollamaUri, defaultModel));

builder.AddCustomAuthentication();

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
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "Registration Core Service API v1");
        options.RoutePrefix = "swagger";
        options.OAuthClientId(builder.Configuration["Keycloak:SwaggerClientId"] ?? "dotnet-practice-swagger");
        options.OAuthUsePkce();
        options.OAuthScopes("openid", "profile", "email");
    });

    app.MapOpenApi();
    app.MapScalarApiReference(options =>
    {
        options.WithTitle("Registration Core Service API");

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
    app.MapGet("/", () => Results.Ok(new { service = "RegistrationCoreService", status = "ok" }));
}

app.MapControllers();

app.Run();
