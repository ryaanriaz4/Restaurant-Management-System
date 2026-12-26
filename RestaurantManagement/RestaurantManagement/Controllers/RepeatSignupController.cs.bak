using System.ComponentModel.DataAnnotations;
using System.Net.Mail;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RestaurantManagement.Data;
using RestaurantManagement.Models;
using RestaurantManagement.Services;

namespace RestaurantManagement.Controllers;

[ApiController]
[Route("api/auth/repeat-signup")]
public class RepeatSignupController : ControllerBase
{
    private const string TokenPrefix = "repeat:";
    private const string FirstAttempt = "RPT000";

    private readonly AppDbContext _db;
    private readonly IEmailService _emailService;
    private readonly PasswordHasher<User> _passwordHasher = new();
    private readonly PasswordHasher<VerificationToken> _codeHasher = new();

    public RepeatSignupController(AppDbContext db, IEmailService emailService)
    {
        _db = db;
        _emailService = emailService;
    }

    [HttpPost("send-code")]
    public async Task<IActionResult> SendCode(RepeatSignupEmailRequest request)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var code = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();

        VerificationToken token;

        await using (var transaction = await _db.Database.BeginTransactionAsync())
        {
            var user = await FindCustomerForUpdate(email);

            if (user is null)
            {
                return NotFound(new { message = "No existing customer account was found." });
            }

            var now = DateTime.Now;

            var activeToken = await _db.VerificationTokens
                .Where(t => t.UserId == user.UserId &&
                            t.LinkToken.StartsWith(TokenPrefix) &&
                            !t.IsUsed &&
                            t.ExpiresAt > now)
                .OrderByDescending(t => t.TokenId)
                .FirstOrDefaultAsync();

            if (activeToken is not null)
            {
                return Conflict(new
                {
                    message = "A code is already active. Use it or wait for it to expire.",
                    expiresInSeconds = (int)Math.Ceiling(
                        (activeToken.ExpiresAt - now).TotalSeconds
                    )
                });
            }

            token = new VerificationToken
            {
                UserId = user.UserId,
                OtpCode = FirstAttempt,
                ExpiresAt = now.AddMinutes(2),
                IsUsed = false
            };

            token.LinkToken = TokenPrefix + _codeHasher.HashPassword(token, code);
            _db.VerificationTokens.Add(token);

            await _db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        try
        {
            await _emailService.SendEmailAsync(
                email,
                "Your Khayyam verification code",
                $"<p>Your code is <strong>{code}</strong>. Enter it on the signup page within 2 minutes.</p>"
            );
        }
        catch (Exception ex) when (ex is SmtpException or TimeoutException)
        {
            await _db.VerificationTokens
                .Where(t => t.TokenId == token.TokenId)
                .ExecuteUpdateAsync(setters =>
                    setters.SetProperty(t => t.IsUsed, true));

            return StatusCode(503, new { message = "Email delivery failed. Please try again." });
        }

        return Ok(new
        {
            expiresInSeconds = Math.Max(
                0,
                (int)Math.Ceiling((token.ExpiresAt - DateTime.Now).TotalSeconds)
            )
        });
    }

    [HttpPost("verify")]
    public async Task<IActionResult> Verify(RepeatSignupVerifyRequest request)
    {
        var email = request.Email.Trim().ToLowerInvariant();

        await using var transaction = await _db.Database.BeginTransactionAsync();

        var user = await FindCustomerForUpdate(email);

        if (user is null)
        {
            return BadRequest(new { message = "The code is invalid or expired." });
        }

        var now = DateTime.Now;
        var token = await _db.VerificationTokens
            .Where(t => t.UserId == user.UserId &&
                        t.LinkToken.StartsWith(TokenPrefix) &&
                        !t.IsUsed &&
                        t.ExpiresAt > now)
            .OrderByDescending(t => t.TokenId)
            .FirstOrDefaultAsync();

        if (token is null)
        {
            return BadRequest(new { message = "The code expired. Request a new one." });
        }

        var codeHash = token.LinkToken[TokenPrefix.Length..];
        var result = _codeHasher.VerifyHashedPassword(token, codeHash, request.OtpCode);

        if (result == PasswordVerificationResult.Failed)
        {
            var attempts = int.Parse(token.OtpCode.AsSpan(3)) + 1;
            token.OtpCode = $"RPT{attempts:D3}";
            token.IsUsed = attempts >= 5;

            await _db.SaveChangesAsync();
            await transaction.CommitAsync();

            return BadRequest(new
            {
                message = token.IsUsed
                    ? "Too many wrong attempts. Request a new code."
                    : "That code is incorrect. Try again."
            });
        }

        user.PasswordHash = _passwordHasher.HashPassword(user, request.Password);
        user.IsVerified = true;
        token.IsUsed = true;

        await _db.SaveChangesAsync();
        await transaction.CommitAsync();

        return Ok(new { message = "Email verified. You can log in with your password." });
    }

    private Task<User?> FindCustomerForUpdate(string email)
    {
        return _db.Users
            .FromSqlInterpolated(
                $"SELECT * FROM dbo.[User] WITH (UPDLOCK, HOLDLOCK) WHERE Email = {email}")
            .Include(user => user.Role)
            .SingleOrDefaultAsync(user => user.Role.RoleName == "Customer");
    }
}

public class RepeatSignupEmailRequest
{
    [Required, EmailAddress, StringLength(150)]
    public string Email { get; set; } = "";
}

public class RepeatSignupVerifyRequest : RepeatSignupEmailRequest
{
    [Required, RegularExpression("[0-9]{6}")]
    public string OtpCode { get; set; } = "";

    [Required, StringLength(128, MinimumLength = 6)]
    public string Password { get; set; } = "";
}