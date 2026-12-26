using Microsoft.EntityFrameworkCore;
using RestaurantManagement.Data;
using RestaurantManagement.DTOs;
using RestaurantManagement.Models;

namespace RestaurantManagement.Services;

public interface IPaymentService
{
    Task<(bool Ok, string Message, object? Data)> PayAsync(User user, PaymentRequest request);
}

public class PaymentService : IPaymentService
{
    private readonly AppDbContext _db;
    private readonly IReceiptService _receipts;
    private readonly IEmailService _email;
    private readonly ILogger<PaymentService> _logger;

    public PaymentService(AppDbContext db, IReceiptService receipts, IEmailService email, ILogger<PaymentService> logger)
    {
        _db = db;
        _receipts = receipts;
        _email = email;
        _logger = logger;
    }

    public async Task<(bool Ok, string Message, object? Data)> PayAsync(User user, PaymentRequest request)
    {
        if (!BillingRules.PaymentMethods.Contains(request.Method))
            return (false, "Payment method must be Cash, Card, or Online Wallet.", null);

        var order = await _db.CustomerOrders
            .Include(o => o.OrderDetails)
            .Include(o => o.Delivery)
            .Include(o => o.Customer).ThenInclude(c => c.User)
            .Include(o => o.Receipt)
            .FirstOrDefaultAsync(o => o.OrderId == request.OrderId);

        if (order == null)
            return (false, "Order not found.", null);
        if (user.Role.RoleName == "Customer" && order.CustomerId != user.Customer?.CustomerId)
            return (false, "You can only pay for your own order.", null);
        if (order.Status == "Cancelled")
            return (false, "This order is cancelled.", null);
        if (order.Receipt != null)
            return (false, "This order is already paid.", null);

        var subtotal = order.OrderDetails.Sum(d => d.Quantity * d.UnitPrice);
        var delivery = order.Delivery?.DeliveryCharge ?? 0;
        var tax = BillingRules.Tax(subtotal);
        var total = subtotal + tax + delivery;
        if (Math.Abs(request.Amount - total) > 0.01m)
            return (false, $"Payment amount must match the bill total of {total:0.00}.", null);

        var payment = new Payment
        {
            OrderId = order.OrderId,
            Method = request.Method,
            Amount = total,
            Status = "Pending",
            PaymentDate = DateTime.Now
        };
        _db.Payments.Add(payment);
        await _db.SaveChangesAsync();

        payment.Status = "Paid";
        await _db.SaveChangesAsync();

        await _db.Entry(order).ReloadAsync();
        if (order.Status == "Pending")
        {
            order.Status = "Confirmed";
            await _db.SaveChangesAsync();
        }

        var receipt = await _receipts.CreateAsync(order, payment, subtotal, tax, delivery, total);

        try
        {
            var body = $"<h3>Khayyam receipt {receipt.ReceiptNo}</h3><p>Order {order.OrderNo}</p><p>Total: Rs {total:0.00}</p><p>Paid by {request.Method}.</p>";
            await _email.SendEmailAsync(order.Customer.User.Email, $"Receipt {receipt.ReceiptNo}", body);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Receipt email could not be sent for {ReceiptNo}", receipt.ReceiptNo);
        }

        return (true, "Payment recorded and receipt generated.", new
        {
            receipt.ReceiptId,
            receipt.ReceiptNo,
            receipt.Subtotal,
            receipt.Tax,
            receipt.DeliveryCharge,
            receipt.TotalAmount,
            payment.Method,
            payment.Status
        });
    }
}
