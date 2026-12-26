using System;
using System.Collections.Generic;

namespace RestaurantManagement.Models;

public partial class Customer
{
    public int CustomerId { get; set; }

    public int UserId { get; set; }

    public string? Phone { get; set; }

    public string? DefaultAddress { get; set; }

    public bool OnboardingDone { get; set; }

    public virtual ICollection<ContactMessage> ContactMessages { get; set; } = new List<ContactMessage>();

    public virtual ICollection<CustomerOrder> CustomerOrders { get; set; } = new List<CustomerOrder>();

    public virtual User User { get; set; } = null!;
}
