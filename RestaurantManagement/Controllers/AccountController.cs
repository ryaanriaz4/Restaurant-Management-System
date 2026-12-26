using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RestaurantManagement.Data;

namespace RestaurantManagement.Controllers;

public static class KhayyamAccountSession
{
    public const string Scheme = "Khayyam.Customer";
    public const string CustomerRole = "Customer";

    private const string PasswordVersionClaim = "khayyam:password-version";

    public static IServiceCollection AddKhayyamAccountSession(
        this IServiceCollection services)
    {
        services.AddAuthentication()
            .AddCookie(Scheme, options =>
            {
                options.Cookie.Name = "Khayyam.Customer.Session";
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;

                options.ExpireTimeSpan = TimeSpan.FromDays(30);
                options.SlidingExpiration = false;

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

                options.Events.OnValidatePrincipal = async context =>
                {
                    var principal = context.Principal;
                    var userId = principal?.FindFirstValue(ClaimTypes.NameIdentifier);
                    var version = principal?.FindFirstValue(PasswordVersionClaim);

                    if (principal?.IsInRole(CustomerRole) != true ||
                        !int.TryParse(userId, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ||
                        id <= 0 ||
                        string.IsNullOrEmpty(version))
                    {
                        context.RejectPrincipal();
                        await context.HttpContext.SignOutAsync(Scheme);
                        return;
                    }

                    var db = context.HttpContext.RequestServices
                        .GetRequiredService<AppDbContext>();

                    var passwordHash = await db.Users
                        .AsNoTracking()
                        .Where(user =>
                            user.UserId == id &&
                            user.IsVerified &&
                            user.Role.RoleName == CustomerRole)
                        .Select(user => user.PasswordHash)
                        .SingleOrDefaultAsync(context.HttpContext.RequestAborted);

                    if (passwordHash is null ||
                        !string.Equals(version, SessionVersion(passwordHash), StringComparison.Ordinal))
                    {
                        context.RejectPrincipal();
                        await context.HttpContext.SignOutAsync(Scheme);
                    }
                };
            });

        services.AddAuthorization();
        return services;
    }

    public static async Task<bool> CreateAsync(
        HttpContext context,
        string email,
        bool rememberMe)
    {
        var db = context.RequestServices.GetRequiredService<AppDbContext>();
        var normalizedEmail = email.Trim().ToLowerInvariant();

        var matches = await db.Users
            .AsNoTracking()
            .Where(user => user.Email == normalizedEmail)
            .Select(user => new
            {
                user.UserId,
                user.PasswordHash,
                user.IsVerified,
                RoleName = user.Role.RoleName
            })
            .Take(2)
            .ToListAsync(context.RequestAborted);

        if (matches.Count != 1)
        {
            return false;
        }

        var user = matches[0];

        if (!user.IsVerified ||
            !string.Equals(user.RoleName?.Trim(), CustomerRole, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.UserId.ToString(CultureInfo.InvariantCulture)),
            new Claim(ClaimTypes.Role, CustomerRole),
            new Claim(PasswordVersionClaim, SessionVersion(user.PasswordHash))
        };

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme));

        await context.SignInAsync(
            Scheme,
            principal,
            new AuthenticationProperties
            {
                IsPersistent = rememberMe,
                ExpiresUtc = rememberMe
                    ? DateTimeOffset.UtcNow.AddDays(30)
                    : DateTimeOffset.UtcNow.AddHours(8)
            });

        return true;
    }

    private static string SessionVersion(string passwordHash)
    {
        return Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(passwordHash))
        );
    }
}

[ApiController]
[Route("api/account")]
[Authorize(
    AuthenticationSchemes = KhayyamAccountSession.Scheme,
    Roles = KhayyamAccountSession.CustomerRole)]
public class AccountController : ControllerBase
{
    private readonly AppDbContext _db;

    public AccountController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet("me")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Me()
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (!int.TryParse(
                userIdClaim,
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var userId) ||
            userId <= 0)
        {
            return Unauthorized();
        }

        var account = await _db.Users
            .AsNoTracking()
            .Where(user =>
                user.UserId == userId &&
                user.IsVerified &&
                user.Role.RoleName == KhayyamAccountSession.CustomerRole)
            .Select(user => new
            {
                fullName = user.FullName,
                email = user.Email,
                phone = user.Customer == null ? null : user.Customer.Phone
            })
            .SingleOrDefaultAsync(HttpContext.RequestAborted);

        return account is null ? Unauthorized() : Ok(account);
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        if (Request.Headers["X-Khayyam-Client"] != "web")
        {
            return BadRequest(new { message = "Invalid logout request." });
        }

        await HttpContext.SignOutAsync(KhayyamAccountSession.Scheme);
        return NoContent();
    }
}