using System.Net;
using System.Net.Http.Headers;
using ApprovalService.Exceptions;

namespace ApprovalService.Services;

public class UserRepositoryClient(HttpClient httpClient, ILogger<UserRepositoryClient> logger)
    : IUserRepositoryClient
{
    private readonly HttpClient _httpClient = httpClient;
    private readonly ILogger<UserRepositoryClient> _logger = logger;

    public Task<User?> GetUserAsync(
        int userId,
        string accessToken,
        CancellationToken cancellationToken = default)
    {
        return SendAsync(
            new HttpRequestMessage(HttpMethod.Get, $"/api/users/{userId}"),
            accessToken,
            $"user {userId}",
            cancellationToken);
    }

    public Task<User?> GetCurrentUserAsync(
        string accessToken,
        CancellationToken cancellationToken = default)
    {
        return SendAsync(
            new HttpRequestMessage(HttpMethod.Post, "/api/users/me"),
            accessToken,
            "current user",
            cancellationToken);
    }

    private async Task<User?> SendAsync(
        HttpRequestMessage httpRequest,
        string accessToken,
        string description,
        CancellationToken cancellationToken)
    {
        using (httpRequest)
        {
            httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

            HttpResponseMessage response;
            try
            {
                response = await _httpClient.SendAsync(httpRequest, cancellationToken);
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
            {
                _logger.LogError(
                    exception, "Users service is unreachable while resolving {Description}", description);
                throw new MicroServiceUnavailableException("Users service is unavailable.", exception);
            }

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                _logger.LogWarning("{Description} was not found in the users service", description);
                return null;
            }

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError(
                    "Users service returned status {StatusCode} while resolving {Description}",
                    (int)response.StatusCode,
                    description);
                throw new MicroServiceUnavailableException(
                    $"Users service returned status code {(int)response.StatusCode}.");
            }

            return await response.Content.ReadFromJsonAsync<User>(cancellationToken);
        }
    }
}
