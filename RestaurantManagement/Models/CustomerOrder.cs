using System;
using System.Collections.Generic;

namespace RestaurantManagement.Models;

public partial class CustomerOrder
{
    public int OrderId { get; set; }

    public int CustomerId { get; set; }

    public string OrderNo { get; set; } = null!;

    public DateTime OrderDate { get; set; }

    public string OrderType { get; set; } = null!;

    public string Status { get; set; } = null!;

    public decimal TotalAmount { get; set; }

    public virtual Customer Customer { get; set; } = null!;

    public virtual Delivery? Delivery { get; set; }

    public virtual ICollection<OrderDetail> OrderDetails { get; set; } = new List<OrderDetail>();

    public virtual ICollection<Payment> Payments { get; set; } = new List<Payment>();

    public virtual Receipt? Receipt { get; set; }
}
