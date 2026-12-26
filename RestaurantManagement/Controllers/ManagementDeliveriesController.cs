using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RestaurantManagement.Data;

namespace RestaurantManagement.Controllers;

[ApiController]
[Route("api/management/deliveries")]
[Authorize(AuthenticationSchemes = KhayyamAdminSession.Scheme, Roles = "Admin")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ManagementDeliveriesController : ControllerBase
{
    private const int PageSize = 25;
    private readonly AppDbContext _db;

    public ManagementDeliveriesController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    public async Task<IActionResult> Get(
        [FromQuery] string filter = "active",
        [FromQuery] int? beforeId = null,
        CancellationToken cancellationToken = default)
    {
        if (filter is not ("active" or "finished" or "all") || beforeId is <= 0)
        {
            return BadRequest(new { message = "Invalid delivery filter." });
        }

        var query = _db.Deliveries.AsNoTracking();

        if (filter == "active")
        {
            query = query.Where(delivery =>
                delivery.Status != "Delivered"
                && delivery.Status != "Cancelled"
                && delivery.Order.Status != "Delivered"
                && delivery.Order.Status != "Cancelled");
        }
        else if (filter == "finished")
        {
            query = query.Where(delivery =>
                delivery.Status == "Delivered"
                || delivery.Status == "Cancelled"
                || delivery.Order.Status == "Delivered"
                || delivery.Order.Status == "Cancelled");
        }

        if (beforeId is int cursor)
        {
            query = query.Where(delivery => delivery.DeliveryId < cursor);
        }

        var deliveries = await query
            .OrderByDescending(delivery => delivery.DeliveryId)
            .Take(PageSize + 1)
            .Select(delivery => new
            {
                deliveryId = delivery.DeliveryId,
                orderId = delivery.OrderId,
                orderNo = delivery.Order.OrderNo,
                customerName = delivery.Order.Customer.User.FullName,
                address = delivery.Address,
                deliveryType = delivery.DeliveryType,
                deliveryStatus = delivery.Status,
                orderStatus = delivery.Order.Status
            })
            .ToListAsync(cancellationToken);

        int? nextBeforeId = null;

        if (deliveries.Count > PageSize)
        {
            deliveries.RemoveAt(PageSize);
            nextBeforeId = deliveries[^1].deliveryId;
        }

        return Ok(new { deliveries, nextBeforeId });
    }
}