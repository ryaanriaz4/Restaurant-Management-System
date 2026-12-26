using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RestaurantManagement.Data;
using CustomerUser = RestaurantManagement.Models.User;

namespace RestaurantManagement.Controllers;

[ApiController]
[Route("api/account/profile")]
[Authorize(
    AuthenticationSchemes = KhayyamAccountSession.Scheme,
    Roles = KhayyamAccountSession.CustomerRole)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CustomerPasswordController(
    AppDbContext db,
    IPasswordHasher<CustomerUser> passwordHasher) : ControllerBase
{
    [HttpPost("password")]
    public async Task<IActionResult> ChangePassword(
        ChangePasswordRequest request,
        CancellationToken cancellationToken)
    {
        if (Request.Headers["X-Khayyam-Client"] != "web")
            return BadRequest(new { message = "Invalid request." });

        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Unauthorized();

        var currentPassword = request.CurrentPassword;
        var newPassword = request.NewPassword;

        if (string.IsNullOrEmpty(currentPassword) || currentPassword.Length > 128)
            return BadRequest(new { message = "Enter your current password." });

        if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length is < 6 or > 128)
            return BadRequest(new { message = "Enter a new password between 6 and 128 characters." });

        if (!string.Equals(newPassword, request.ConfirmPassword, StringComparison.Ordinal))
            return BadRequest(new { message = "The new passwords do not match." });

        if (string.Equals(currentPassword, newPassword, StringComparison.Ordinal))
            return BadRequest(new { message = "Choose a password different from your current password." });

        var customerQuery = db.Users.Where(user =>
            user.UserId == userId &&
            user.IsVerified &&
            user.Role.RoleName == KhayyamAccountSession.CustomerRole);

        var customer = await customerQuery.AsNoTracking()
            .SingleOrDefaultAsync(cancellationToken);

        if (customer is null)
            return Unauthorized();

        var originalHash = customer.PasswordHash;
        var verification = passwordHasher.VerifyHashedPassword(
            customer, originalHash, currentPassword);

        if (verification == PasswordVerificationResult.Failed)
            return BadRequest(new { message = "Your current password is incorrect." });

        var newHash = passwordHasher.HashPassword(customer, newPassword);

        var updated = await customerQuery
            .Where(user => user.PasswordHash == originalHash)
            .ExecuteUpdateAsync(
                update => update.SetProperty(user => user.PasswordHash, newHash),
                cancellationToken);

        if (updated != 1)
            return Conflict(new { message = "Your account changed. Sign in again and retry." });

        await HttpContext.SignOutAsync(KhayyamAccountSession.Scheme);

        return Ok(new
        {
            message = "Password changed. Sign in again with your new password."
        });
    }

    public sealed record ChangePasswordRequest(
        string? CurrentPassword,
        string? NewPassword,
        string? ConfirmPassword);
}