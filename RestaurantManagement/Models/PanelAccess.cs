using System;
using System.Collections.Generic;

namespace RestaurantManagement.Models;

public partial class PanelAccess
{
    public int AccessId { get; set; }

    public int? RoleId { get; set; }

    public int PanelId { get; set; }

    public int? UserId { get; set; }

    public virtual Panel Panel { get; set; } = null!;

    public virtual Role? Role { get; set; }

    public virtual User? User { get; set; }
}
