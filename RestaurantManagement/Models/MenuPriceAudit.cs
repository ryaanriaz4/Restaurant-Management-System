using System;
using System.Collections.Generic;

namespace RestaurantManagement.Models;

public partial class MenuPriceAudit
{
    public int AuditId { get; set; }

    public int ItemId { get; set; }

    public decimal OldPrice { get; set; }

    public decimal NewPrice { get; set; }

    public DateTime ChangedAt { get; set; }

    public virtual MenuItem Item { get; set; } = null!;
}
