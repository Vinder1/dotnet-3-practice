using System.Security.Claims;
using RegistrationCoreService.DTOs;

namespace RegistrationCoreService.Services;

public interface IUserService
{
    Task<RegisterResponse> RegisterAsync(RegisterRequest request);
    Task<LoginResponse> LoginAsync(LoginRequest request);
    Task<UserResponse> GetOrCreateFromPrincipalAsync(ClaimsPrincipal principal);
    Task<IReadOnlyCollection<UserResponse>> GetUsersAsync(FilterUsersRequest filter);
    Task<UserResponse> GetByIdAsync(int id);
    Task<UserResponse> UpdateAsync(int id, UpdateUserRequest request);
    Task<bool> DeleteAsync(int id);
}
