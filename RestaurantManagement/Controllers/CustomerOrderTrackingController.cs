using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RestaurantManagement.Data;

namespace RestaurantManagement.Controllers;

[ApiController]
[Route("api/customer/order-tracking")]
[Authorize(AuthenticationSchemes = "Khayyam.Customer")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CustomerOrderTrackingController : ControllerBase
{
    private readonly AppDbContext _db;

    public CustomerOrderTrackingController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet("{orderId:int}")]
    public async Task<IActionResult> Get(
        int orderId,
        CancellationToken cancellationToken)
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (!int.TryParse(userIdClaim, out var userId) || userId <= 0)
        {
            return Unauthorized();
        }

        var order = await _db.CustomerOrders
            .AsNoTracking()
            .Where(row => row.OrderId == orderId && row.Customer.UserId == userId)
            .Select(row => new
            {
                orderNo = row.OrderNo,
                orderStatus = row.Status,
                deliveryType = row.Delivery == null ? null : row.Delivery.DeliveryType,
                deliveryStatus = row.Delivery == null ? null : row.Delivery.Status
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (order is null)
        {
            return NotFound(new { message = "Order not found." });
        }

        return Ok(order);
    }
}