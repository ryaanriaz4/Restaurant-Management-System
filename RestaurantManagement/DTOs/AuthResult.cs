namespace RestaurantManagement.DTOs;

public record AuthResult(
    bool Success,
    string Message,
    string? Token = null,
    int? UserId = null,
    string? FullName = null,
    bool OnboardingDone = false,
    string? Redirect = null)
{
    public string? Role { get; init; }
}