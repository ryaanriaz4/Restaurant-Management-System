using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RestaurantManagement.Data;

namespace RestaurantManagement.Controllers;

[ApiController]
[Route("api/management/orders")]
[Authorize(AuthenticationSchemes = KhayyamAdminSession.Scheme)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ManagementOrdersController(AppDbContext db) : ControllerBase
{
    private const string DeliveryOrderType = "Delivery";

    public sealed record AdvanceRequest(string? CurrentStatus);

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        if (!await IsAdminAsync(cancellationToken))
            return Forbid(KhayyamAdminSession.Scheme);

        var orders = await db.CustomerOrders
            .AsNoTracking()
            .Where(order => order.OrderType == DeliveryOrderType)
            .OrderByDescending(order => order.OrderDate)
            .ThenByDescending(order => order.OrderId)
            .Take(50)
            .Select(order => new
            {
                order.OrderId,
                order.OrderNo,
                order.OrderDate,
                order.Status,
                order.TotalAmount,
                customerName = order.Customer.User.FullName,
                address = order.Delivery == null ? null : order.Delivery.Address,
                deliveryStatus = order.Delivery == null ? null : order.Delivery.Status,
                payment = order.Payments
                    .OrderByDescending(payment => payment.PaymentId)
                    .Select(payment => new { payment.Method, payment.Status })
                    .FirstOrDefault(),
                items = order.OrderDetails
                    .OrderBy(item => item.DetailId)
                    .Select(item => new { item.Item.ItemName, item.Quantity })
                    .ToList()
            })
            .ToListAsync(cancellationToken);

        return Ok(orders.Select(order => new
        {
            order.OrderId,
            order.OrderNo,
            order.OrderDate,
            order.Status,
            order.TotalAmount,
            order.customerName,
            order.address,
            order.deliveryStatus,
            order.payment,
            order.items,
            nextStatus = NextStatus(order.Status)
        }));
    }

    [HttpPost("{orderId:int}/advance")]
    [Consumes("application/json")]
    public async Task<IActionResult> Advance(
        int orderId,
        AdvanceRequest request,
        CancellationToken cancellationToken)
    {
        if (!await IsAdminAsync(cancellationToken))
            return Forbid(KhayyamAdminSession.Scheme);

        var nextStatus = NextStatus(request.CurrentStatus);

        if (orderId <= 0 || nextStatus is null)
            return BadRequest(new { message = "This order cannot advance from that status." });

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // Match the status the admin saw so a stale page cannot advance the order twice.
        var updated = await db.CustomerOrders
            .Where(order => order.OrderId == orderId
                && order.OrderType == DeliveryOrderType
                && order.Status == request.CurrentStatus)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(order => order.Status, nextStatus),
                cancellationToken);

        if (updated == 0)
        {
            return Conflict(new
            {
                message = "This order has changed. Refresh the list and check its current status."
            });
        }

        // Delivery stays Pending while the restaurant confirms the order.
        if (nextStatus != "Confirmed")
        {
            await db.Deliveries
                .Where(delivery => delivery.OrderId == orderId)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(delivery => delivery.Status, nextStatus),
                    cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return Ok(new { status = nextStatus });
    }

    private async Task<bool> IsAdminAsync(CancellationToken cancellationToken)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
            || userId <= 0)
        {
            return false;
        }

        return await db.Users.AnyAsync(user =>
            user.UserId == userId
            && user.IsVerified
            && user.Role.RoleName == "Admin",
            cancellationToken);
    }

    private static string? NextStatus(string? status) => status switch
    {
        "Pending" => "Confirmed",
        "Confirmed" => "Preparing",
        "Preparing" => "Dispatched",
        "Dispatched" => "Delivered",
        _ => null
    };
}
