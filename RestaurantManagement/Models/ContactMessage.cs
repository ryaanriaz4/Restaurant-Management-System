using System;
using System.Collections.Generic;

namespace RestaurantManagement.Models;

public partial class ContactMessage
{
    public int MessageId { get; set; }

    public int CustomerId { get; set; }

    public string Subject { get; set; } = null!;

    public string MessageText { get; set; } = null!;

    public DateTime SentAt { get; set; }

    public virtual Customer Customer { get; set; } = null!;
}
