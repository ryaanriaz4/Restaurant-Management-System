using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RestaurantManagement.Data;
using RestaurantManagement.Models;

namespace RestaurantManagement.Controllers;

[ApiController]
[Route("api/customer/contact-messages")]
[Authorize(AuthenticationSchemes = "Khayyam.Customer")]
public sealed class CustomerContactController(AppDbContext db) : ControllerBase
{
    public sealed record ContactMessageRequest(string? Subject, string? MessageText);

    [HttpPost]
    [Consumes("application/json")]
    public async Task<IActionResult> Send(
        ContactMessageRequest request,
        CancellationToken cancellationToken)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
            || userId <= 0)
        {
            return Unauthorized();
        }

        var subject = request.Subject?.Trim() ?? "";
        var messageText = request.MessageText?.Trim() ?? "";

        if (subject.Length is < 1 or > 150 || messageText.Length is < 1 or > 1000)
        {
            return BadRequest(new
            {
                success = false,
                message = "Enter a subject of up to 150 characters and a message of up to 1,000 characters."
            });
        }

        var customerId = await db.Customers
            .AsNoTracking()
            .Where(customer => customer.UserId == userId)
            .Select(customer => (int?)customer.CustomerId)
            .SingleOrDefaultAsync(cancellationToken);

        if (customerId is null)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                success = false,
                message = "Sign in with a customer account to send a message."
            });
        }

        var message = new ContactMessage
        {
            CustomerId = customerId.Value,
            Subject = subject,
            MessageText = messageText,
            SentAt = DateTime.Now
        };

        db.ContactMessages.Add(message);
        await db.SaveChangesAsync(cancellationToken);

        return StatusCode(StatusCodes.Status201Created, new
        {
            success = true,
            messageId = message.MessageId
        });
    }
}