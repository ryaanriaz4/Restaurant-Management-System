using System;
using System.Collections.Generic;

namespace RestaurantManagement.Models;

public partial class Panel
{
    public int PanelId { get; set; }

    public string PanelName { get; set; } = null!;

    public bool IsActive { get; set; }

    public virtual ICollection<PanelAccess> PanelAccesses { get; set; } = new List<PanelAccess>();
}
