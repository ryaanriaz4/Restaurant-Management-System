using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using RestaurantManagement.Data;
using RestaurantManagement.DTOs;
using RestaurantManagement.Models;

namespace RestaurantManagement.Services;

public interface IReceiptService
{
    Task<Receipt> CreateAsync(CustomerOrder order, Payment payment, decimal subtotal, decimal tax, decimal delivery, decimal total);
    Task<(bool Ok, string Message, object? Data)> GetAsync(User user, int receiptId);
}

public class ReceiptService : IReceiptService
{
    private readonly AppDbContext _db;
    private readonly ILogger<ReceiptService> _logger;

    public ReceiptService(AppDbContext db, ILogger<ReceiptService> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task<Receipt> CreateAsync(CustomerOrder order, Payment payment, decimal subtotal, decimal tax, decimal delivery, decimal total)
    {
        var receipt = new Receipt
        {
            OrderId = order.OrderId,
            PaymentId = payment.PaymentId,
            ReceiptNo = $"RCP-{DateTime.Now:yyyyMMdd}-{payment.PaymentId:0000}",
            Subtotal = subtotal,
            Tax = tax,
            DeliveryCharge = delivery,
            TotalAmount = total
        };
        _db.Receipts.Add(receipt);
        await _db.SaveChangesAsync();
        return receipt;
    }

    public async Task<(bool Ok, string Message, object? Data)> GetAsync(User user, int receiptId)
    {
        ReceiptHeaderRow? header = null;
        try
        {
            var rows = await _db.Database.SqlQueryRaw<ReceiptHeaderRow>(
                "EXEC dbo.sp_GetReceipt @ReceiptId",
                new SqlParameter("@ReceiptId", receiptId)).ToListAsync();
            header = rows.FirstOrDefault();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "sp_GetReceipt failed for {ReceiptId}", receiptId);
        }

        var receipt = await _db.Receipts
            .Include(r => r.Order).ThenInclude(o => o.Customer).ThenInclude(c => c.User)
            .Include(r => r.Order).ThenInclude(o => o.OrderDetails).ThenInclude(d => d.Item)
            .Include(r => r.Payment)
            .FirstOrDefaultAsync(r => r.ReceiptId == receiptId);

        if (receipt == null && header == null)
            return (false, "Receipt not found.", null);

        if (user.Role.RoleName == "Customer")
        {
            var ownerId = receipt?.Order.CustomerId;
            if (ownerId != user.Customer?.CustomerId)
                return (false, "You can only open your own receipts.", null);
        }

        var lines = receipt?.Order.OrderDetails.Select(d => new
        {
            d.Item.ItemName,
            d.Quantity,
            d.UnitPrice,
            lineTotal = d.Quantity * d.UnitPrice
        }).ToList();

        return (true, "Receipt loaded.", new
        {
            receiptId = header?.ReceiptId ?? receipt!.ReceiptId,
            receiptNo = header?.ReceiptNo ?? receipt!.ReceiptNo,
            orderId = header?.OrderId ?? receipt!.OrderId,
            orderNo = header?.OrderNo ?? receipt!.Order.OrderNo,
            orderDate = header?.OrderDate ?? receipt!.Order.OrderDate,
            orderType = header?.OrderType ?? receipt!.Order.OrderType,
            customerName = header?.CustomerName ?? receipt!.Order.Customer.User.FullName,
            subtotal = header?.Subtotal ?? receipt!.Subtotal,
            tax = header?.Tax ?? receipt!.Tax,
            deliveryCharge = header?.DeliveryCharge ?? receipt!.DeliveryCharge,
            totalAmount = header?.TotalAmount ?? receipt!.TotalAmount,
            paymentMethod = header?.PaymentMethod ?? receipt!.Payment.Method,
            paymentStatus = header?.PaymentStatus ?? receipt!.Payment.Status,
            lines
        });
    }
}
