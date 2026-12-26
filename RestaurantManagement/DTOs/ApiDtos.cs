namespace RestaurantManagement.DTOs;

public class MenuWriteRequest
{
    public string ItemName { get; set; } = "";
    public int CategoryId { get; set; }
    public decimal Price { get; set; }
    public string? ImageUrl { get; set; }
    public bool IsAvailable { get; set; } = true;
    public string? OtpCode { get; set; }
}

public class OrderItemRequest
{
    public int ItemId { get; set; }
    public int Quantity { get; set; }
}

public class CreateOrderRequest
{
    public string OrderType { get; set; } = "Delivery";
    public string? DeliveryType { get; set; }
    public string? Address { get; set; }
    public List<OrderItemRequest> Items { get; set; } = new();
}

public class PaymentRequest
{
    public int OrderId { get; set; }
    public string Method { get; set; } = "";
    public decimal Amount { get; set; }
}

public class StatusRequest
{
    public string Status { get; set; } = "";
}

public class OnboardingRequest
{
    public string Phone { get; set; } = "";
    public string Address { get; set; } = "";
}

public class ContactRequest
{
    public string Subject { get; set; } = "";
    public string MessageText { get; set; } = "";
}

public class PanelWriteRequest
{
    public string PanelName { get; set; } = "";
    public bool IsActive { get; set; } = true;
}

public class PanelAccessRequest
{
    public int PanelId { get; set; }
    public int? RoleId { get; set; }
    public int? UserId { get; set; }
}

public class OtpRequest
{
    public string OtpCode { get; set; } = "";
}

public class CreateUserRequest
{
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public string Password { get; set; } = "";
    public string RoleName { get; set; } = "Staff";
    public string? Phone { get; set; }
}

public class ChangeRoleRequest
{
    public string RoleName { get; set; } = "";
    public string OtpCode { get; set; } = "";
}

public class SummaryRow
{
    public decimal TodaySales { get; set; }
    public decimal TotalRevenue { get; set; }
    public int TotalOrders { get; set; }
    public int PendingOrders { get; set; }
}

public class RevenueRow
{
    public DateTime SaleDate { get; set; }
    public decimal Revenue { get; set; }
}

public class TopItemRow
{
    public string ItemName { get; set; } = "";
    public int QtySold { get; set; }
    public decimal Revenue { get; set; }
}

public class CategorySalesRow
{
    public string CategoryName { get; set; } = "";
    public decimal Revenue { get; set; }
}

public class StatusCountRow
{
    public string Status { get; set; } = "";
    public int OrderCount { get; set; }
}

public class ReceiptHeaderRow
{
    public int ReceiptId { get; set; }
    public string ReceiptNo { get; set; } = "";
    public int OrderId { get; set; }
    public string OrderNo { get; set; } = "";
    public DateTime OrderDate { get; set; }
    public string OrderType { get; set; } = "";
    public string CustomerName { get; set; } = "";
    public decimal Subtotal { get; set; }
    public decimal Tax { get; set; }
    public decimal DeliveryCharge { get; set; }
    public decimal TotalAmount { get; set; }
    public string PaymentMethod { get; set; } = "";
    public string PaymentStatus { get; set; } = "";
}
