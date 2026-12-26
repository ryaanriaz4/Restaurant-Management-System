using RestaurantManagement.DTOs;

namespace RestaurantManagement.Services;

public interface IAuthService
{
    Task<AuthResult> SignupAsync(SignupRequest request);
    Task<AuthResult> LoginAsync(LoginRequest request);
}