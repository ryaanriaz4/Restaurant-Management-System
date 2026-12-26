using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RestaurantManagement.Data;

namespace RestaurantManagement.Controllers;

[ApiController]
[Route("api/management/dashboard")]
[Authorize(AuthenticationSchemes = KhayyamAdminSession.Scheme)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ManagementDashboardController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Dashboard(CancellationToken cancellationToken)
    {
        var claim = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (!int.TryParse(claim, out var userId) || userId <= 0)
            return Unauthorized();

        var admin = await db.Users
            .AsNoTracking()
            .Where(user => user.UserId == userId
                && user.IsVerified
                && user.Role.RoleName == "Admin")
            .Select(user => new { user.FullName })
            .SingleOrDefaultAsync(cancellationToken);

        if (admin is null)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                message = "An admin account is required."
            });
        }

        var totalOrders = await db.CustomerOrders.CountAsync(cancellationToken);

        var pendingOrders = await db.CustomerOrders
            .CountAsync(order => order.Status == "Pending", cancellationToken);

        var paidTotal = await db.Payments
            .Where(payment => payment.Status == "Paid")
            .SumAsync(payment => (decimal?)payment.Amount, cancellationToken) ?? 0m;

        var messages = await db.ContactMessages
            .AsNoTracking()
            .OrderByDescending(message => message.SentAt)
            .ThenByDescending(message => message.MessageId)
            .Take(25)
            .Select(message => new
            {
                message.MessageId,
                message.Subject,
                message.MessageText,
                message.SentAt,
                senderName = message.Customer.User.FullName,
                senderEmail = message.Customer.User.Email
            })
            .ToListAsync(cancellationToken);

        return Ok(new
        {
            adminName = admin.FullName,
            totalOrders,
            pendingOrders,
            paidTotal,
            messages
        });
    }
}
