using System.Data;
using System.Net.Mail;
using System.Security.Cryptography;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using RestaurantManagement.Data;
using RestaurantManagement.Models;

namespace RestaurantManagement.Services;

public class VerificationService : IVerificationService
{
    private readonly AppDbContext _db;
    private readonly IEmailService _emailService;
    private readonly ILogger<VerificationService> _logger;

    public VerificationService(
        AppDbContext db,
        IEmailService emailService,
        ILogger<VerificationService> logger)
    {
        _db = db;
        _emailService = emailService;
        _logger = logger;
    }

    public async Task SendOtpAsync(int userId, string email)
    {
        var otp = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();

        var token = new VerificationToken
        {
            UserId = userId,
            OtpCode = otp,
            LinkToken = Guid.NewGuid().ToString("N"),
            ExpiresAt = DateTime.Now.AddMinutes(2),
            IsUsed = false
        };

        await using (var transaction = await _db.Database.BeginTransactionAsync())
        {
            await _db.VerificationTokens
                .Where(t => t.UserId == userId && !t.IsUsed)
                .ExecuteUpdateAsync(setters =>
                    setters.SetProperty(t => t.IsUsed, true));

            _db.VerificationTokens.Add(token);
            await _db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        const string subject = "Your Khayyam verification code";
        var body = $"""
            <h3>Welcome to Khayyam</h3>
            <p>Enter this verification code on the signup page:</p>
            <p><strong>{otp}</strong></p>
            <p>This code expires in 2 minutes.</p>
            """;

        try
        {
            await _emailService.SendEmailAsync(email, subject, body);
        }
        catch (Exception ex) when (ex is SmtpException or TimeoutException)
        {
            await _db.VerificationTokens
                .Where(t => t.TokenId == token.TokenId && !t.IsUsed)
                .ExecuteUpdateAsync(setters =>
                    setters.SetProperty(t => t.IsUsed, true));

            _logger.LogWarning(ex, "Verification email failed for user {UserId}.", userId);
            throw;
        }
    }

    public async Task<bool> VerifyOtpAsync(int userId, string otpCode)
    {
        var code = otpCode?.Trim();

        if (code is null || code.Length != 6 || !code.All(char.IsAsciiDigit))
            return false;

        try
        {
            var isValid = new SqlParameter("@IsValid", SqlDbType.Bit)
            {
                Direction = ParameterDirection.Output
            };

            await _db.Database.ExecuteSqlRawAsync(
                "EXEC dbo.sp_VerifyOtp @UserId, @OtpCode, @IsValid OUTPUT",
                new SqlParameter("@UserId", userId),
                new SqlParameter("@OtpCode", code),
                isValid);

            return isValid.Value is bool valid && valid;
        }
        catch (SqlException ex) when (ex.Number == 2812)
        {
            _logger.LogWarning(
                ex, "sp_VerifyOtp was not found. Checking the code in Entity Framework.");
        }

        var now = DateTime.Now;
        var token = await _db.VerificationTokens
            .Where(t => t.UserId == userId && t.OtpCode == code
                        && !t.IsUsed && t.ExpiresAt > now)
            .OrderByDescending(t => t.TokenId)
            .FirstOrDefaultAsync();

        if (token is null)
            return false;

        var user = await _db.Users.FirstAsync(u => u.UserId == userId);
        token.IsUsed = true;
        user.IsVerified = true;

        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<(bool Ok, string Message)> VerifyLinkAsync(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
            return (false, "This verification link is not valid.");

        var row = await _db.VerificationTokens
            .Include(t => t.User)
            .FirstOrDefaultAsync(t => t.LinkToken == token);

        if (row is null)
            return (false, "This verification link is not valid.");

        if (row.User.IsVerified)
            return (true, "This account is already verified. You can log in.");

        if (row.IsUsed)
            return (false, "This verification link has already been used.");

        if (row.ExpiresAt <= DateTime.Now)
            return (false, "This verification link has expired.");

        row.IsUsed = true;
        row.User.IsVerified = true;

        await _db.SaveChangesAsync();
        return (true, "Email verified. You can log in now.");
    }
}