using System.Globalization;
using LightWeightPOS.Domain.Enums;

namespace LightWeightPOS.Web.Helpers;

/// <summary>Presentation-only formatting shared by Razor views.</summary>
public static class Display
{
    public static string Usd(decimal value)
        => "$" + value.ToString("N2", CultureInfo.InvariantCulture);

    public static string Khr(decimal value)
        => value.ToString("N0", CultureInfo.InvariantCulture) + " KHR";

    public static string Money(decimal value, CurrencyCode currency)
        => currency == CurrencyCode.Khr ? Khr(value) : Usd(value);

    public static string Number(decimal value)
        => value.ToString("N0", CultureInfo.InvariantCulture);

    public static string QuantityChange(int value)
        => value > 0 ? "+" + value.ToString("N0", CultureInfo.InvariantCulture) : "−" + Math.Abs(value).ToString("N0", CultureInfo.InvariantCulture);

    public static string PaymentMethodLabel(PaymentMethod method) => method switch
    {
        PaymentMethod.Cash => "Cash",
        PaymentMethod.Khqr => "KHQR",
        PaymentMethod.Card => "Card",
        _ => method.ToString()
    };

    public static string PaymentStatusLabel(PaymentStatus status) => status switch
    {
        PaymentStatus.Captured => "Captured",
        PaymentStatus.Pending => "Pending",
        PaymentStatus.Failed => "Failed",
        PaymentStatus.Refunded => "Refunded",
        _ => status.ToString()
    };

    public static string CurrencyLabel(CurrencyCode currency) => currency == CurrencyCode.Khr ? "KHR" : "USD";

    public static string StockLabel(string status) => status switch
    {
        "out" => "Out of stock",
        "low" => "Low stock",
        _ => "In stock"
    };

    public static string StockBadgeClass(string status) => status switch
    {
        "out" => "badge badge-danger",
        "low" => "badge badge-warning",
        _ => "badge badge-success"
    };

    public static string Initials(string? fullName)
    {
        var parts = (fullName ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            return "?";
        }

        return parts.Length == 1
            ? char.ToUpperInvariant(parts[0][0]).ToString()
            : string.Concat(char.ToUpperInvariant(parts[0][0]), char.ToUpperInvariant(parts[^1][0]));
    }
}
