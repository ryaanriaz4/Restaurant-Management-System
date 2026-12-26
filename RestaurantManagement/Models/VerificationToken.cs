using System;
using System.Collections.Generic;

namespace RestaurantManagement.Models;

public partial class VerificationToken
{
    public int TokenId { get; set; }

    public int UserId { get; set; }

    public string LinkToken { get; set; } = null!;

    public string OtpCode { get; set; } = null!;

    public DateTime ExpiresAt { get; set; }

    public bool IsUsed { get; set; }

    public virtual User User { get; set; } = null!;
}
