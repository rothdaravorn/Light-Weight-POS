using LightWeightPOS.Application.Common;

namespace LightWeightPOS.Application.Checkout;

public sealed record PricingLineInput(
    int ProductId,
    string ProductName,
    string Sku,
    bool IsTaxable,
    decimal UnitPriceUsd,
    int Quantity);

public sealed record PricedLine(
    int ProductId,
    string ProductName,
    string Sku,
    bool IsTaxable,
    decimal UnitPriceUsd,
    int Quantity,
    decimal LineTotalUsd);

public sealed record PricingResult(
    IReadOnlyList<PricedLine> Lines,
    decimal SubtotalUsd,
    decimal DiscountPercent,
    decimal DiscountTotalUsd,
    decimal TaxRatePercent,
    decimal TaxTotalUsd,
    decimal TotalUsd);

/// <summary>
/// Pure, deterministic pricing rules shared by checkout quotes, completed sales and seed data.
/// The browser never supplies money values that are persisted: only product ids, quantities
/// and a discount percentage are accepted, then this engine recomputes every amount.
/// </summary>
public static class PricingEngine
{
    public static PricingResult Calculate(IEnumerable<PricingLineInput> inputs, decimal discountPercent, decimal taxRatePercent)
    {
        var lines = inputs.Select(line =>
        {
            var unitPrice = Money.RoundUsd(line.UnitPriceUsd);
            return new PricedLine(
                line.ProductId,
                line.ProductName,
                line.Sku,
                line.IsTaxable,
                unitPrice,
                line.Quantity,
                Money.RoundUsd(unitPrice * line.Quantity));
        }).ToList();

        var subtotal = Money.RoundUsd(lines.Sum(l => l.LineTotalUsd));
        var discount = Money.RoundUsd(subtotal * discountPercent / 100m);

        // The order discount applies proportionally to taxable and non-taxable lines,
        // so tax is computed on the discounted taxable merchandise value.
        var taxableSubtotal = Money.RoundUsd(lines.Where(l => l.IsTaxable).Sum(l => l.LineTotalUsd));
        var discountedTaxable = taxableSubtotal * (100m - discountPercent) / 100m;
        var tax = Money.RoundUsd(discountedTaxable * taxRatePercent / 100m);

        var total = Money.RoundUsd(subtotal - discount + tax);
        if (total < 0m)
        {
            total = 0m;
        }

        return new PricingResult(lines, subtotal, discountPercent, discount, taxRatePercent, tax, total);
    }
}
