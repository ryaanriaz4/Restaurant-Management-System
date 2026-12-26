using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RestaurantManagement.Data;
using RestaurantManagement.DTOs;
using RestaurantManagement.Services;

namespace RestaurantManagement.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly IAuthService _auth;
    private readonly IVerificationService _verificationService;
    private readonly AppDbContext _context;

    public AuthController(
        IAuthService auth,
        IVerificationService verificationService,
        AppDbContext context)
    {
        _auth = auth;
        _verificationService = verificationService;
        _context = context;
    }

    [HttpPost("signup")]
    public async Task<IActionResult> Signup(SignupRequest request)
    {
        var result = await _auth.SignupAsync(request);

        if (!result.Success)
        {
            return BadRequest(new { success = false, message = result.Message });
        }

        return Ok(new { success = true, message = result.Message });
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login(
        LoginRequest request,
        [FromQuery] bool rememberMe = false,
        CancellationToken cancellationToken = default)
    {
        var result = await _auth.LoginAsync(request);

        if (!result.Success)
        {
            return BadRequest(new { success = false, message = result.Message });
        }

        var account = await _context.Users
            .AsNoTracking()
            .Where(user => user.UserId == result.UserId)
            .Select(user => new
            {
                user.UserId,
                user.FullName,
                user.Email,
                user.IsVerified,
                RoleName = user.Role.RoleName
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (account is null ||
            !string.Equals(account.Email, request.Email.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return Unauthorized(new
            {
                success = false,
                message = "Could not confirm the signed-in account. Please try again."
            });
        }

        var roleName = account.RoleName?.Trim();

        if (string.Equals(roleName, "Admin", StringComparison.OrdinalIgnoreCase))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                success = false,
                message = "Use the Admin Panel to sign in with an admin account."
            });
        }

        if (!string.Equals(roleName, "Customer", StringComparison.OrdinalIgnoreCase))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                success = false,
                message = "This account does not have customer access."
            });
        }

        if (!account.IsVerified)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                success = false,
                message = "Verify your email before signing in."
            });
        }

        // The session helper accepts an email address, so it must identify one user.
        var matchingUserIds = await _context.Users
            .AsNoTracking()
            .Where(user => user.Email == account.Email)
            .Select(user => user.UserId)
            .Take(2)
            .ToListAsync(cancellationToken);

        if (matchingUserIds.Count != 1 || matchingUserIds[0] != account.UserId)
        {
            return Conflict(new
            {
                success = false,
                message = "This email matches more than one account. Contact the restaurant for help."
            });
        }

        var sessionCreated = await KhayyamAccountSession.CreateAsync(
            HttpContext,
            account.Email,
            rememberMe);

        if (!sessionCreated)
        {
            return Unauthorized(new
            {
                success = false,
                message = "Could not start your customer session. Please log in again."
            });
        }

        return Ok(new
        {
            success = true,
            message = result.Message,
            redirect = "/index.html",
            userId = account.UserId,
            fullName = account.FullName,
            role = "Customer",
            onboardingDone = result.OnboardingDone
        });
    }

    [HttpGet("verify-link")]
    public async Task<IActionResult> VerifyLink([FromQuery] string token)
    {
        var result = await _verificationService.VerifyLinkAsync(token);
        var color = result.Ok ? "#155724" : "#721c24";
        var message = HtmlEncoder.Default.Encode(result.Message);

        var html = $"""
            <!DOCTYPE html>
            <html lang="en">
            <head>
                <meta charset="utf-8">
                <meta name="viewport" content="width=device-width, initial-scale=1">
                <title>Email Verification | Khayyam Restaurant</title>
                <link rel="stylesheet" href="/css/home.css">
            </head>
            <body class="checkout-page">
                <main class="checkout-main">
                    <section class="checkout-panel" aria-labelledby="verification-title">
                        <h1 id="verification-title">Email verification</h1>
                        <p style="color:{color}">{message}</p>
                        <a class="button" href="/login.html">Go to login</a>
                    </section>
                </main>
            </body>
            </html>
            """;

        return Content(html, "text/html");
    }

    [HttpPost("send-otp")]
    public async Task<IActionResult> SendOtp()
    {
        var (user, error) = await UserContext.RequireAsync(Request, _context);

        if (error is not null)
        {
            return error;
        }

        await _verificationService.SendOtpAsync(user!.UserId, user.Email);

        return Ok(new
        {
            success = true,
            message = "A security code was sent to your email."
        });
    }

    [HttpPost("verify-otp")]
    public async Task<IActionResult> VerifyOtp(VerifyOtpRequest request)
    {
        var user = await _context.Users
            .FirstOrDefaultAsync(row => row.Email == request.Email);

        if (user is null)
        {
            return BadRequest(new { success = false, message = "User not found." });
        }

        var isValid = await _verificationService.VerifyOtpAsync(user.UserId, request.OtpCode);

        if (!isValid)
        {
            return BadRequest(new { success = false, message = "Invalid or expired OTP." });
        }

        user.IsVerified = true;
        await _context.SaveChangesAsync();

        return Ok(new { success = true, message = "Email verified successfully!" });
    }
}