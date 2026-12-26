using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using RestaurantManagement.Data;
using RestaurantManagement.DTOs;
using RestaurantManagement.Models;

namespace RestaurantManagement.Services;

public class AuthService : IAuthService
{
    private readonly AppDbContext _db;
    private readonly IVerificationService _verificationService;
    private readonly PasswordHasher<User> _hasher = new();

    public AuthService(
        AppDbContext db,
        IVerificationService verificationService)
    {
        _db = db;
        _verificationService = verificationService;
    }

    public async Task<AuthResult> SignupAsync(SignupRequest request)
    {
        var email = request.Email.Trim().ToLowerInvariant();

        var existingUser = await _db.Users
            .Include(user => user.Role)
            .SingleOrDefaultAsync(user => user.Email == email);

        if (existingUser is not null)
        {
            var passwordCheck = _hasher.VerifyHashedPassword(
                existingUser,
                existingUser.PasswordHash,
                request.Password
            );

            if (existingUser.Role.RoleName != "Customer"
                || passwordCheck == PasswordVerificationResult.Failed)
            {
                return new AuthResult(
                    false,
                    "Use the existing customer account password for this email."
                );
            }

            var now = DateTime.Now;

            var hasActiveCode = await _db.VerificationTokens.AnyAsync(token =>
                token.UserId == existingUser.UserId &&
                !token.IsUsed &&
                token.ExpiresAt > now
            );

            if (hasActiveCode)
            {
                return new AuthResult(
                    false,
                    "Your current code is still valid. Use it or wait for it to expire."
                );
            }

            await _verificationService.SendOtpAsync(
                existingUser.UserId,
                existingUser.Email
            );

            return new AuthResult(
                true,
                "A new verification code was sent. It expires in 2 minutes."
            );
        }

        var customerRole = await _db.Roles
            .SingleOrDefaultAsync(role => role.RoleName == "Customer");

        if (customerRole is null)
        {
            return new AuthResult(false, "Customer role is missing in the database.");
        }

        var user = new User
        {
            RoleId = customerRole.RoleId,
            FullName = request.Name.Trim(),
            Email = email,
            IsVerified = false,
            Customer = new Customer
            {
                Phone = string.IsNullOrWhiteSpace(request.Phone)
                    ? null
                    : request.Phone.Trim()
            }
        };

        user.PasswordHash = _hasher.HashPassword(user, request.Password);

        _db.Users.Add(user);
        await _db.SaveChangesAsync();

        await _verificationService.SendOtpAsync(user.UserId, user.Email);

        return new AuthResult(
            true,
            "Account created. Check your email for a code that expires in 2 minutes."
        );
    }

    public async Task<AuthResult> LoginAsync(LoginRequest request)
    {
        var email = request.Email.Trim().ToLowerInvariant();

        var user = await _db.Users
            .AsNoTracking()
            .Include(account => account.Role)
            .Include(account => account.Customer)
            .SingleOrDefaultAsync(account => account.Email == email);

        if (user is null)
        {
            return new AuthResult(false, "Invalid email or password.");
        }

        var passwordCheck = _hasher.VerifyHashedPassword(
            user,
            user.PasswordHash,
            request.Password
        );

        if (passwordCheck == PasswordVerificationResult.Failed)
        {
            return new AuthResult(false, "Invalid email or password.");
        }

        if (!user.IsVerified)
        {
            return new AuthResult(
                false,
                "Please verify your email address before logging in."
            );
        }

        var roleName = user.Role?.RoleName?.Trim();

        if (string.IsNullOrWhiteSpace(roleName))
        {
            return new AuthResult(
                false,
                "Your account has no assigned role. Please contact the restaurant."
            );
        }

        var redirectUrl = roleName switch
        {
            "Admin" => "/admin.html",
            "Owner" => "/owner-dashboard.html",
            _ => "/index.html"
        };

        return new AuthResult(
            true,
            "Login successful!",
            UserId: user.UserId,
            FullName: user.FullName,
            OnboardingDone: user.Customer?.OnboardingDone ?? false,
            Redirect: redirectUrl
        )
        {
            Role = roleName
        };
    }
}