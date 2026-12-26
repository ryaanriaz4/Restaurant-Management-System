using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RestaurantManagement.Data;
using RestaurantManagement.DTOs;
using RestaurantManagement.Models;

namespace RestaurantManagement.Controllers;

public static class KhayyamAdminSession
{
    public const string Scheme = "Khayyam.Admin";

    private const string PasswordVersionClaim = "khayyam:admin-password-version";

    public static IServiceCollection AddKhayyamAdminSession(this IServiceCollection services)
    {
        services.AddAuthentication()
            .AddCookie(Scheme, options =>
            {
                options.Cookie.Name = "Khayyam.Admin.Session";
                options.Cookie.Path = "/";
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
                options.ExpireTimeSpan = TimeSpan.FromHours(8);

                options.Events.OnRedirectToLogin = context =>
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return Task.CompletedTask;
                };

                options.Events.OnRedirectToAccessDenied = context =>
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return Task.CompletedTask;
                };

                options.Events.OnValidatePrincipal = ValidateAdminAsync;
            });

        services.PostConfigure<CookieAuthenticationOptions>(
            KhayyamAccountSession.Scheme,
            options =>
            {
                var validateCustomer = options.Events.OnValidatePrincipal;

                options.Events.OnValidatePrincipal = async context =>
                {
                    await validateCustomer(context);

                    if (context.Principal is null)
                    {
                        return;
                    }

                    var id = context.Principal.FindFirstValue(ClaimTypes.NameIdentifier);
                    var db = context.HttpContext.RequestServices
                        .GetRequiredService<AppDbContext>();

                    var isCustomer = int.TryParse(id, out var userId)
                        && await db.Users.AsNoTracking().AnyAsync(
                            user => user.UserId == userId
                                && user.IsVerified
                                && user.Role.RoleName == "Customer",
                            context.HttpContext.RequestAborted);

                    if (!isCustomer)
                    {
                        context.RejectPrincipal();
                        await context.HttpContext.SignOutAsync(KhayyamAccountSession.Scheme);
                    }
                };
            });

        return services;
    }

    public static Task SignInAsync(HttpContext context, int userId, string passwordHash)
    {
        var identity = new ClaimsIdentity(
            new[]
            {
                new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                new Claim(ClaimTypes.Role, "Admin"),
                new Claim(PasswordVersionClaim, GetPasswordVersion(passwordHash))
            },
            Scheme);

        return context.SignInAsync(
            Scheme,
            new ClaimsPrincipal(identity),
            new AuthenticationProperties { IsPersistent = false });
    }

    private static async Task ValidateAdminAsync(CookieValidatePrincipalContext context)
    {
        var id = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
        var passwordVersion = context.Principal?.FindFirstValue(PasswordVersionClaim);

        if (!int.TryParse(id, out var userId) || string.IsNullOrEmpty(passwordVersion))
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(Scheme);
            return;
        }

        var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();

        var passwordHash = await db.Users.AsNoTracking()
            .Where(user => user.UserId == userId
                && user.IsVerified
                && user.Role.RoleName == "Admin")
            .Select(user => user.PasswordHash)
            .SingleOrDefaultAsync(context.HttpContext.RequestAborted);

        if (passwordHash is null || passwordVersion != GetPasswordVersion(passwordHash))
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(Scheme);
        }
    }

    private static string GetPasswordVersion(string passwordHash)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(passwordHash)));
    }
}

[ApiController]
[Route("api/admin-session")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AdminSessionController : ControllerBase
{
    private readonly AppDbContext _db;

    public AdminSessionController(AppDbContext db)
    {
        _db = db;
    }

    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<IActionResult> Login(
        LoginRequest request,
        CancellationToken cancellationToken)
    {
        if (Request.Headers["X-Khayyam-Client"].ToString() != "web")
        {
            return BadRequest(new { success = false, message = "Invalid sign-in request." });
        }

        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.Password))
        {
            return InvalidCredentials();
        }

        var email = request.Email.Trim().ToLowerInvariant();

        var matchingAdmins = await _db.Users.AsNoTracking()
            .Where(user => user.Email == email
                && user.IsVerified
                && user.Role.RoleName == "Admin")
            .Take(2)
            .ToListAsync(cancellationToken);

        if (matchingAdmins.Count != 1)
        {
            return InvalidCredentials();
        }

        var admin = matchingAdmins[0];
        var hasher = HttpContext.RequestServices.GetService<IPasswordHasher<User>>()
            ?? new PasswordHasher<User>();

        PasswordVerificationResult verification;

        try
        {
            verification = hasher.VerifyHashedPassword(
                admin,
                admin.PasswordHash,
                request.Password);
        }
        catch (FormatException)
        {
            return InvalidCredentials();
        }

        if (verification == PasswordVerificationResult.Failed)
        {
            return InvalidCredentials();
        }

        await KhayyamAdminSession.SignInAsync(
            HttpContext,
            admin.UserId,
            admin.PasswordHash);

        return Ok(new { success = true });
    }

    [AllowAnonymous]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        if (Request.Headers["X-Khayyam-Client"].ToString() != "web")
        {
            return BadRequest(new { success = false, message = "Invalid sign-out request." });
        }

        await HttpContext.SignOutAsync(KhayyamAdminSession.Scheme);
        return Ok(new { success = true });
    }

    private IActionResult InvalidCredentials()
    {
        return Unauthorized(new
        {
            success = false,
            message = "Enter a valid admin email and password."
        });
    }
}