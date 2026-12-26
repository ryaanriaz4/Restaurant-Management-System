using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using RestaurantManagement.Data;

namespace RestaurantManagement.Services;

public interface IDeliveryService
{
    Task<object?> GetAsync(int deliveryId);
    Task<(bool Ok, string Message)> UpdateStatusAsync(int deliveryId, string status);
}

public class DeliveryService : IDeliveryService
{
    private readonly AppDbContext _db;
    private readonly ILogger<DeliveryService> _logger;

    public DeliveryService(AppDbContext db, ILogger<DeliveryService> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task<object?> GetAsync(int deliveryId)
    {
        var delivery = await _db.Deliveries
            .Include(d => d.Order).ThenInclude(o => o.Customer).ThenInclude(c => c.User)
            .FirstOrDefaultAsync(d => d.DeliveryId == deliveryId);
        if (delivery == null)
            return null;

        return new
        {
            delivery.DeliveryId,
            delivery.OrderId,
            delivery.Order.OrderNo,
            delivery.Address,
            delivery.DeliveryType,
            delivery.DeliveryCharge,
            delivery.Status,
            orderStatus = delivery.Order.Status,
            customerName = delivery.Order.Customer.User.FullName
        };
    }

    public async Task<(bool Ok, string Message)> UpdateStatusAsync(int deliveryId, string status)
    {
        if (!BillingRules.DeliveryStatuses.Contains(status))
            return (false, "Delivery status must be Pending, Preparing, Dispatched, Delivered, or Cancelled.");

        var exists = await _db.Deliveries.AnyAsync(d => d.DeliveryId == deliveryId);
        if (!exists)
            return (false, "Delivery not found.");

        try
        {
            await _db.Database.ExecuteSqlRawAsync(
                "EXEC dbo.sp_UpdateDeliveryStatus @DeliveryId, @Status",
                new SqlParameter("@DeliveryId", deliveryId),
                new SqlParameter("@Status", status));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "sp_UpdateDeliveryStatus failed. Updating with Entity Framework.");
            var delivery = await _db.Deliveries.Include(d => d.Order).FirstAsync(d => d.DeliveryId == deliveryId);
            delivery.Status = status;
            delivery.Order.Status = status;
            await _db.SaveChangesAsync();
        }

        return (true, "Delivery status updated.");
    }
}
