namespace RestaurantManagement.Services;

public abstract class DeliveryOption
{
    public abstract string Name { get; }
    public abstract decimal Charge { get; }
    public abstract string SpeedNote { get; }

    public static DeliveryOption Create(string? type)
    {
        if (string.Equals(type, "Express", StringComparison.OrdinalIgnoreCase))
            return new ExpressDelivery();
        return new StandardDelivery();
    }
}

public class StandardDelivery : DeliveryOption
{
    public override string Name => "Standard";
    public override decimal Charge => BillingRules.StandardCharge;
    public override string SpeedNote => "Prepared in the normal queue.";
}

public class ExpressDelivery : DeliveryOption
{
    public override string Name => "Express";
    public override decimal Charge => BillingRules.ExpressCharge;
    public override string SpeedNote => "Prepared and delivered first, with an extra charge.";
}

public static class BillingRules
{
    public const decimal TaxRate = 0.05m;
    public const decimal StandardCharge = 150m;
    public const decimal ExpressCharge = 350m;

    public static decimal Tax(decimal subtotal) => Math.Round(subtotal * TaxRate, 2, MidpointRounding.AwayFromZero);

    public static readonly string[] OrderStatuses = ["Pending", "Confirmed", "Preparing", "Dispatched", "Delivered", "Cancelled"];
    public static readonly string[] DeliveryStatuses = ["Pending", "Preparing", "Dispatched", "Delivered", "Cancelled"];
    public static readonly string[] PaymentMethods = ["Cash", "Card", "Online Wallet"];
}
