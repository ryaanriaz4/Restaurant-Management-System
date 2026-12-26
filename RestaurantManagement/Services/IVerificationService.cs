namespace RestaurantManagement.Services;

public interface IVerificationService
{
    Task SendOtpAsync(int userId, string email);
    Task<bool> VerifyOtpAsync(int userId, string otpCode);
    Task<(bool Ok, string Message)> VerifyLinkAsync(string token);
}