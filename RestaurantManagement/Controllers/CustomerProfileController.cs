using System.Globalization;
using System.Net.Mail;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using RestaurantManagement.Data;
using RestaurantManagement.Services;
using CustomerUser = RestaurantManagement.Models.User;

namespace RestaurantManagement.Controllers;

[ApiController]
[Route("api/account/profile")]
[Authorize(AuthenticationSchemes = "Khayyam.Customer", Roles = "Customer")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CustomerProfileController(
    AppDbContext db,
    IEmailService emailService,
    IPasswordHasher<CustomerUser> passwordHasher,
    IMemoryCache cache,
    ILogger<CustomerProfileController> logger) : ControllerBase
{
    private const string CustomerScheme = "Khayyam.Customer";
    private static readonly object EmailChangeLock = new();

    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
    {
        var profile = await CurrentCustomer()
            .Select(user => new
            {
                user.FullName,
                user.Email,
                Phone = user.Customer == null ? null : user.Customer.Phone
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (profile is null) return Unauthorized();
        return Ok(profile);
    }

    [HttpPut]
    public async Task<IActionResult> Save(
        ProfileRequest request,
        CancellationToken cancellationToken)
    {
        if (!IsWebRequest()) return BadRequest(new { message = "Invalid request." });

        var name = request.FullName?.Trim() ?? "";
        var phone = request.Phone?.Trim() ?? "";

        if (name.Length is < 1 or > 100)
            return BadRequest(new { message = "Enter a name between 1 and 100 characters." });

        if (phone.Length > 0 &&
            (phone.Length > 20 ||
             !Regex.IsMatch(phone, @"^\+?[0-9 ()-]+$") ||
             phone.Count(char.IsAsciiDigit) is < 7 or > 15))
        {
            return BadRequest(new { message = "Enter a valid phone number, such as 0300 1234567." });
        }

        var user = await CurrentCustomer()
            .Include(item => item.Customer)
            .SingleOrDefaultAsync(cancellationToken);

        if (user is null) return Unauthorized();

        user.FullName = name;
        user.Customer ??= new RestaurantManagement.Models.Customer();
        user.Customer.Phone = phone.Length == 0 ? null : phone;

        await db.SaveChangesAsync(cancellationToken);

        return Ok(new { user.FullName, user.Email, user.Customer.Phone });
    }

    [HttpPost("email/request")]
    public async Task<IActionResult> RequestEmailChange(
        EmailChangeRequest request,
        CancellationToken cancellationToken)
    {
        if (!IsWebRequest()) return BadRequest(new { message = "Invalid request." });

        var newEmail = request.NewEmail?.Trim().ToLowerInvariant() ?? "";
        if (newEmail.Length > 150 ||
            !MailAddress.TryCreate(newEmail, out var address) ||
            address.Address != newEmail)
        {
            return BadRequest(new { message = "Enter a valid new email address." });
        }

        var user = await CurrentCustomer().AsNoTracking()
            .SingleOrDefaultAsync(cancellationToken);

        if (user is null) return Unauthorized();

        var password = request.CurrentPassword;
        if (string.IsNullOrEmpty(password) || password.Length > 1024 ||
            passwordHasher.VerifyHashedPassword(user, user.PasswordHash, password) ==
                PasswordVerificationResult.Failed)
        {
            return BadRequest(new { message = "Your current password is incorrect." });
        }

        if (string.Equals(user.Email, newEmail, StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { message = "Enter a different email address." });

        if (await db.Users.AnyAsync(item => item.Email == newEmail, cancellationToken))
            return Conflict(new { message = "That email is already in use." });

        var code = RandomNumberGenerator.GetInt32(0, 1_000_000)
            .ToString("D6", CultureInfo.InvariantCulture);

        var pending = new PendingEmailChange(user.Email, newEmail, code);
        var pendingKey = PendingKey(user.UserId);
        var sendKey = $"customer-email-change-send:{user.UserId}";

        lock (EmailChangeLock)
        {
            if (cache.TryGetValue(sendKey, out _))
                return StatusCode(429, new { message = "Wait one minute before requesting another code." });

            cache.Set(sendKey, true, TimeSpan.FromMinutes(1));
            cache.Set(pendingKey, pending, TimeSpan.FromMinutes(10));
        }

        try
        {
            await emailService.SendEmailAsync(
                newEmail,
                "Verify your new Khayyam email address",
                $"Your email change code is {code}. It expires in 10 minutes.");
        }
        catch (Exception error) when (
            error is SmtpException or TimeoutException or InvalidOperationException)
        {
            logger.LogWarning("Could not send a customer email change code.");

            lock (EmailChangeLock)
            {
                if (cache.TryGetValue<PendingEmailChange>(pendingKey, out var current) &&
                    ReferenceEquals(current, pending))
                {
                    cache.Remove(pendingKey);
                }
            }

            return StatusCode(503, new { message = "Could not send the verification email. Try again shortly." });
        }

        return Ok(new { message = "Verification code sent to your new email address." });
    }

    [HttpPost("email/confirm")]
    public async Task<IActionResult> ConfirmEmailChange(
        ConfirmEmailRequest request,
        CancellationToken cancellationToken)
    {
        if (!IsWebRequest()) return BadRequest(new { message = "Invalid request." });

        var code = request.Code?.Trim() ?? "";
        if (code.Length != 6 || !code.All(char.IsAsciiDigit))
            return BadRequest(new { message = "Enter the six-digit verification code." });

        var user = await CurrentCustomer().AsNoTracking()
            .SingleOrDefaultAsync(cancellationToken);

        if (user is null) return Unauthorized();

        var key = PendingKey(user.UserId);
        PendingEmailChange pending;

        lock (EmailChangeLock)
        {
            if (!cache.TryGetValue<PendingEmailChange>(key, out var current) ||
                current is null ||
                current.OriginalEmail != user.Email)
            {
                return BadRequest(new { message = "This code has expired. Request a new code." });
            }

            if (current.Code != code)
            {
                current.FailedAttempts++;

                if (current.FailedAttempts >= 5)
                {
                    cache.Remove(key);
                    return BadRequest(new { message = "Too many incorrect attempts. Request a new code." });
                }

                return BadRequest(new { message = "That verification code is incorrect." });
            }

            pending = current;
            cache.Remove(key);
        }

        if (await db.Users.AnyAsync(
            item => item.UserId != user.UserId && item.Email == pending.NewEmail,
            cancellationToken))
        {
            return Conflict(new { message = "That email is already in use." });
        }

        try
        {
            var updated = await CurrentCustomer()
                .Where(item => item.Email == pending.OriginalEmail)
                .ExecuteUpdateAsync(
                    update => update.SetProperty(item => item.Email, pending.NewEmail),
                    cancellationToken);

            if (updated != 1)
                return Conflict(new { message = "Your account changed. Request a new code." });
        }
        catch (SqlException error) when (error.Number is 2601 or 2627)
        {
            return Conflict(new { message = "That email is already in use." });
        }

        await HttpContext.SignOutAsync(CustomerScheme);
        return Ok(new { message = "Email updated. Sign in again using your new email address." });
    }

    private IQueryable<CustomerUser> CurrentCustomer()
    {
        var id = int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
            ? userId
            : 0;

        return db.Users.Where(user =>
            user.UserId == id && user.IsVerified && user.Role.RoleName == "Customer");
    }

    private bool IsWebRequest() => Request.Headers["X-Khayyam-Client"] == "web";

    private static string PendingKey(int userId) => $"customer-email-change:{userId}";

    public sealed record ProfileRequest(string? FullName, string? Phone);
    public sealed record EmailChangeRequest(string? NewEmail, string? CurrentPassword);
    public sealed record ConfirmEmailRequest(string? Code);

    private sealed record PendingEmailChange(string OriginalEmail, string NewEmail, string Code)
    {
        public int FailedAttempts { get; set; }
    }
}