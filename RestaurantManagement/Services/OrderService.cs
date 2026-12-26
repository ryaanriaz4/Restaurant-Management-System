using System.Data;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using RestaurantManagement.Data;
using RestaurantManagement.DTOs;
using RestaurantManagement.Models;

namespace RestaurantManagement.Services;

public interface IOrderService
{
    Task<(bool Ok, string Message, object? Data)> CreateAsync(User user, CreateOrderRequest request);
    Task<List<object>> ListAsync(User user, string? status, string? search);
    Task<(bool Ok, string Message)> UpdateStatusAsync(int orderId, string status);
    Task<(bool Ok, string Message)> CancelAsync(User user, int orderId);
}

public class OrderService : IOrderService
{
    private readonly AppDbContext _db;
    private readonly ILogger<OrderService> _logger;

    public OrderService(AppDbContext db, ILogger<OrderService> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task<(bool Ok, string Message, object? Data)> CreateAsync(User user, CreateOrderRequest request)
    {
        if (user.Customer == null || !user.Customer.OnboardingDone)
            return (false, "Finish onboarding before placing an order.", null);

        var type = request.OrderType?.Trim() ?? "";
        if (type is not ("Delivery" or "Takeaway" or "Dine-in"))
            return (false, "Order type must be Delivery, Takeaway, or Dine-in.", null);

        var items = request.Items.Where(i => i.ItemId > 0 && i.Quantity > 0).ToList();
        if (items.Count == 0)
            return (false, "Add at least one item.", null);

        var ids = items.Select(i => i.ItemId).Distinct().ToList();
        var menu = await _db.MenuItems.Where(m => ids.Contains(m.ItemId) && m.IsAvailable).ToListAsync();
        if (menu.Count != ids.Count)
            return (false, "One or more items are unavailable.", null);

        string? address = null;
        string? deliveryType = null;
        decimal deliveryCharge = 0;
        if (type == "Delivery")
        {
            address = (request.Address ?? user.Customer.DefaultAddress ?? "").Trim();
            if (address.Length < 5)
                return (false, "Enter a delivery address.", null);
            if (address.Length > 250)
                address = address[..250];
            var option = DeliveryOption.Create(request.DeliveryType);
            deliveryType = option.Name;
            deliveryCharge = option.Charge;
        }

        var json = JsonSerializer.Serialize(items.Select(i => new { itemId = i.ItemId, quantity = i.Quantity }));
        try
        {
            var orderId = new SqlParameter("@OrderId", SqlDbType.Int) { Direction = ParameterDirection.Output };
            var orderNo = new SqlParameter("@OrderNo", SqlDbType.NVarChar, 30) { Direction = ParameterDirection.Output };
            var subtotalParam = new SqlParameter("@Subtotal", SqlDbType.Decimal) { Precision = 10, Scale = 2, Direction = ParameterDirection.Output };

            await _db.Database.ExecuteSqlRawAsync(
                "EXEC dbo.sp_CreateOrder @CustomerId, @OrderType, @Address, @DeliveryType, @DeliveryCharge, @ItemsJson, @OrderId OUTPUT, @OrderNo OUTPUT, @Subtotal OUTPUT",
                new SqlParameter("@CustomerId", user.Customer.CustomerId),
                new SqlParameter("@OrderType", type),
                new SqlParameter("@Address", (object?)address ?? DBNull.Value),
                new SqlParameter("@DeliveryType", (object?)deliveryType ?? DBNull.Value),
                new SqlParameter("@DeliveryCharge", deliveryCharge),
                new SqlParameter("@ItemsJson", json),
                orderId,
                orderNo,
                subtotalParam);

            var subtotal = Convert.ToDecimal(subtotalParam.Value);
            var tax = BillingRules.Tax(subtotal);
            return (true, "Order placed. Continue to payment.", new
            {
                orderId = Convert.ToInt32(orderId.Value),
                orderNo = Convert.ToString(orderNo.Value),
                subtotal,
                tax,
                deliveryCharge,
                totalDue = subtotal + tax + deliveryCharge
            });
        }
        catch (Exception ex) when (IsMissingProcedure(ex))
        {
            _logger.LogWarning(ex, "sp_CreateOrder is missing. Creating the order with Entity Framework.");
            return await CreateWithEfAsync(user, type, address, deliveryType, deliveryCharge, items, menu);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Create order failed.");
            return (false, "The order could not be saved. Check that the database script has been applied.", null);
        }
    }

    private async Task<(bool Ok, string Message, object? Data)> CreateWithEfAsync(
        User user, string type, string? address, string? deliveryType, decimal deliveryCharge,
        List<OrderItemRequest> items, List<MenuItem> menu)
    {
        var orderNo = $"ORD-{DateTime.Now:yyyyMMdd}-{Random.Shared.Next(1000, 9999)}";
        var order = new CustomerOrder
        {
            CustomerId = user.Customer!.CustomerId,
            OrderNo = orderNo,
            OrderType = type,
            Status = "Pending",
            TotalAmount = 0,
            OrderDate = DateTime.Now
        };
        _db.CustomerOrders.Add(order);
        await _db.SaveChangesAsync();

        foreach (var line in items)
        {
            var menuItem = menu.First(m => m.ItemId == line.ItemId);
            _db.OrderDetails.Add(new OrderDetail
            {
                OrderId = order.OrderId,
                ItemId = line.ItemId,
                Quantity = line.Quantity,
                UnitPrice = menuItem.Price
            });
        }
        await _db.SaveChangesAsync();

        var subtotal = items.Sum(line => line.Quantity * menu.First(m => m.ItemId == line.ItemId).Price);
        order.TotalAmount = subtotal;
        if (type == "Delivery")
        {
            _db.Deliveries.Add(new Delivery
            {
                OrderId = order.OrderId,
                Address = address!,
                DeliveryType = deliveryType!,
                DeliveryCharge = deliveryCharge,
                Status = "Pending"
            });
        }
        await _db.SaveChangesAsync();

        var tax = BillingRules.Tax(subtotal);
        return (true, "Order placed. Continue to payment.", new
        {
            order.OrderId,
            order.OrderNo,
            subtotal,
            tax,
            deliveryCharge,
            totalDue = subtotal + tax + deliveryCharge
        });
    }

    public async Task<List<object>> ListAsync(User user, string? status, string? search)
    {
        var query = _db.CustomerOrders
            .Include(o => o.Customer).ThenInclude(c => c.User)
            .Include(o => o.OrderDetails).ThenInclude(d => d.Item)
            .Include(o => o.Delivery)
            .Include(o => o.Payments)
            .Include(o => o.Receipt)
            .AsQueryable();

        if (user.Role.RoleName == "Customer")
            query = query.Where(o => o.CustomerId == user.Customer!.CustomerId);
        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(o => o.Status == status);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(o => o.OrderNo.Contains(term) || o.Customer.User.FullName.Contains(term));
        }

        var rows = await query.OrderByDescending(o => o.OrderDate).Take(200).ToListAsync();
        return rows.Select(o =>
        {
            var subtotal = o.OrderDetails.Sum(d => d.Quantity * d.UnitPrice);
            var charge = o.Delivery?.DeliveryCharge ?? 0;
            var tax = o.Receipt?.Tax ?? BillingRules.Tax(subtotal);
            var due = o.Receipt?.TotalAmount ?? (subtotal + tax + charge);
            return (object)new
            {
                o.OrderId,
                o.OrderNo,
                o.OrderDate,
                o.OrderType,
                o.Status,
                customerName = o.Customer.User.FullName,
                subtotal,
                tax,
                deliveryCharge = charge,
                totalDue = due,
                deliveryId = o.Delivery?.DeliveryId,
                deliveryType = o.Delivery?.DeliveryType,
                deliveryStatus = o.Delivery?.Status,
                address = o.Delivery?.Address,
                paymentStatus = o.Payments.OrderByDescending(p => p.PaymentId).Select(p => p.Status).FirstOrDefault(),
                receiptId = o.Receipt?.ReceiptId,
                receiptNo = o.Receipt?.ReceiptNo,
                items = o.OrderDetails.Select(d => new { d.Item.ItemName, d.Quantity, d.UnitPrice })
            };
        }).ToList();
    }

    public async Task<(bool Ok, string Message)> UpdateStatusAsync(int orderId, string status)
    {
        if (!BillingRules.OrderStatuses.Contains(status))
            return (false, "That order status is not allowed.");

        var order = await _db.CustomerOrders.Include(o => o.Delivery).FirstOrDefaultAsync(o => o.OrderId == orderId);
        if (order == null)
            return (false, "Order not found.");

        order.Status = status;
        if (order.Delivery != null && BillingRules.DeliveryStatuses.Contains(status))
            order.Delivery.Status = status;
        await _db.SaveChangesAsync();
        return (true, "Order status updated.");
    }

    public async Task<(bool Ok, string Message)> CancelAsync(User user, int orderId)
    {
        var order = await _db.CustomerOrders.Include(o => o.Payments).Include(o => o.Delivery)
            .FirstOrDefaultAsync(o => o.OrderId == orderId);
        if (order == null)
            return (false, "Order not found.");
        if (user.Role.RoleName == "Customer" && order.CustomerId != user.Customer?.CustomerId)
            return (false, "You can only cancel your own order.");
        if (order.Payments.Any(p => p.Status == "Paid"))
            return (false, "A paid order cannot be cancelled here.");
        if (order.Status is "Delivered" or "Cancelled")
            return (false, "This order can no longer be cancelled.");

        order.Status = "Cancelled";
        if (order.Delivery != null)
            order.Delivery.Status = "Cancelled";
        await _db.SaveChangesAsync();
        return (true, "Order cancelled.");
    }

    private static bool IsMissingProcedure(Exception ex)
    {
        for (var current = ex; current != null; current = current.InnerException)
        {
            if (current.Message.Contains("Could not find stored procedure", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }
}
