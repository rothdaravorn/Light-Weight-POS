using LightWeightPOS.Application.Common;

namespace LightWeightPOS.Application.Checkout;

public sealed record PricingLineInput(
    int ProductId,
    string ProductName,
    string Sku,
    bool IsTaxable,
    decimal UnitPriceKhr,
    int Quantity);

public sealed record PricedLine(
    int ProductId,
    string ProductName,
    string Sku,
    bool IsTaxable,
    decimal UnitPriceKhr,
    int Quantity,
    decimal LineTotalKhr);

public sealed record PricingResult(
    IReadOnlyList<PricedLine> Lines,
    decimal SubtotalKhr,
    decimal DiscountPercent,
    decimal DiscountTotalKhr,
    decimal TaxRatePercent,
    decimal TaxTotalKhr,
    decimal TotalKhr);

/// <summary>
/// Pure, deterministic pricing rules shared by checkout quotes, completed sales and seed data.
/// KHR is the store's base currency, so every amount is computed in whole riel. The browser
/// never supplies money values that are persisted: only product ids, quantities and a discount
/// percentage are accepted, then this engine recomputes every amount.
/// </summary>
public static class PricingEngine
{
    public static PricingResult Calculate(IEnumerable<PricingLineInput> inputs, decimal discountPercent, decimal taxRatePercent)
    {
        var lines = inputs.Select(line =>
        {
            var unitPrice = Money.RoundKhr(line.UnitPriceKhr);
            return new PricedLine(
                line.ProductId,
                line.ProductName,
                line.Sku,
                line.IsTaxable,
                unitPrice,
                line.Quantity,
                Money.RoundKhr(unitPrice * line.Quantity));
        }).ToList();

        var subtotal = Money.RoundKhr(lines.Sum(l => l.LineTotalKhr));
        var discount = Money.RoundKhr(subtotal * discountPercent / 100m);

        // The order discount applies proportionally to taxable and non-taxable lines,
        // so tax is computed on the discounted taxable merchandise value.
        var taxableSubtotal = Money.RoundKhr(lines.Where(l => l.IsTaxable).Sum(l => l.LineTotalKhr));
        var discountedTaxable = taxableSubtotal * (100m - discountPercent) / 100m;
        var tax = Money.RoundKhr(discountedTaxable * taxRatePercent / 100m);

        var total = Money.RoundKhr(subtotal - discount + tax);
        if (total < 0m)
        {
            total = 0m;
        }

        return new PricingResult(lines, subtotal, discountPercent, discount, taxRatePercent, tax, total);
    }
}
