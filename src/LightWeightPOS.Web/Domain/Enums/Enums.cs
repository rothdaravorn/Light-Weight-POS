namespace LightWeightPOS.Domain.Enums;

public enum PaymentMethod
{
    Cash = 1,
    Khqr = 2,
    Card = 3
}

public enum CurrencyCode
{
    Usd = 1,
    Khr = 2
}

public enum PaymentStatus
{
    Pending = 1,
    Captured = 2,
    Failed = 3,
    Refunded = 4
}

public enum SaleStatus
{
    Completed = 1,
    Voided = 2
}
