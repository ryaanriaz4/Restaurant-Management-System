using System;
using System.Collections.Generic;

namespace RestaurantManagement.Models;

public partial class Receipt
{
    public int ReceiptId { get; set; }

    public int OrderId { get; set; }

    public int PaymentId { get; set; }

    public string ReceiptNo { get; set; } = null!;

    public decimal Subtotal { get; set; }

    public decimal Tax { get; set; }

    public decimal DeliveryCharge { get; set; }

    public decimal TotalAmount { get; set; }

    public virtual CustomerOrder Order { get; set; } = null!;

    public virtual Payment Payment { get; set; } = null!;
}
