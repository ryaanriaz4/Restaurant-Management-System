using System;
using System.Collections.Generic;

namespace RestaurantManagement.Models;

public partial class Delivery
{
    public int DeliveryId { get; set; }

    public int OrderId { get; set; }

    public string Address { get; set; } = null!;

    public string DeliveryType { get; set; } = null!;

    public decimal DeliveryCharge { get; set; }

    public string Status { get; set; } = null!;

    public virtual CustomerOrder Order { get; set; } = null!;
}
