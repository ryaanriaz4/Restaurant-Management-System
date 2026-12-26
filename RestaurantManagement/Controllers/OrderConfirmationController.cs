using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RestaurantManagement.Data;

namespace RestaurantManagement.Controllers;

[ApiController]
[Route("api/customer/order-confirmations")]
[Authorize(AuthenticationSchemes = "Khayyam.Customer")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class OrderConfirmationController(AppDbContext db) : ControllerBase
{
    [HttpGet("{orderId:int}")]
    public async Task<IActionResult> Get(
        int orderId,
        CancellationToken cancellationToken)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
            || userId <= 0)
        {
            return Unauthorized();
        }

        var order = await db.CustomerOrders
            .AsNoTracking()
            .Where(order => order.OrderId == orderId
                && order.Customer.UserId == userId)
            .Select(order => new
            {
                order.OrderNo,
                order.TotalAmount,
                orderStatus = order.Status,
                dishes = order.OrderDetails
                    .OrderBy(detail => detail.DetailId)
                    .Select(detail => new
                    {
                        detail.Item.ItemName,
                        detail.Quantity,
                        detail.UnitPrice,
                        lineTotal = detail.Quantity * detail.UnitPrice
                    })
                    .ToList(),
                payment = order.Payments
                    .OrderByDescending(payment => payment.PaymentId)
                    .Select(payment => new
                    {
                        payment.Method,
                        payment.Status
                    })
                    .FirstOrDefault()
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (order is null)
            return NotFound(new { message = "This order was not found for your account." });

        return Ok(order);
    }
}