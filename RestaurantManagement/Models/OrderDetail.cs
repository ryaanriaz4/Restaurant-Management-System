using System;
using System.Collections.Generic;

namespace RestaurantManagement.Models;

public partial class OrderDetail
{
    public int DetailId { get; set; }

    public int OrderId { get; set; }

    public int ItemId { get; set; }

    public int Quantity { get; set; }

    public decimal UnitPrice { get; set; }

    public virtual MenuItem Item { get; set; } = null!;

    public virtual CustomerOrder Order { get; set; } = null!;
}
