using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RestaurantManagement.Data;

namespace RestaurantManagement.Controllers;

[ApiController]
[Route("api/customer/my-orders")]
[Authorize(AuthenticationSchemes = "Khayyam.Customer")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class MyOrdersController : ControllerBase
{
    private const int PageSize = 20;
    private readonly AppDbContext _db;

    public MyOrdersController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    public async Task<IActionResult> Get(
        [FromQuery] int? beforeId,
        CancellationToken cancellationToken)
    {
        var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        if (!int.TryParse(userIdClaim, out var userId) || userId <= 0)
            return Unauthorized();

        if (beforeId is <= 0)
            return BadRequest(new { message = "Invalid order page." });

        var query = _db.CustomerOrders
            .AsNoTracking()
            .Where(order => order.Customer.UserId == userId);

        if (beforeId is int cursor)
            query = query.Where(order => order.OrderId < cursor);

        var orders = await query
            .OrderByDescending(order => order.OrderId)
            .Take(PageSize + 1)
            .Select(order => new
            {
                orderId = order.OrderId,
                orderNo = order.OrderNo,
                orderDate = order.OrderDate,
                totalAmount = order.TotalAmount,
                orderStatus = order.Status,
                payment = order.Payments
                    .OrderByDescending(payment => payment.PaymentId)
                    .Select(payment => new
                    {
                        method = payment.Method,
                        status = payment.Status
                    })
                    .FirstOrDefault()
            })
            .ToListAsync(cancellationToken);

        int? nextBeforeId = null;

        if (orders.Count > PageSize)
        {
            orders.RemoveAt(PageSize);
            nextBeforeId = orders[^1].orderId;
        }

        return Ok(new { orders, nextBeforeId });
    }
}