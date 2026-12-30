using LightWeightPOS.Application.Checkout;
using LightWeightPOS.Application.Common;

namespace LightWeightPOS.Tests;

public sealed class PricingEngineTests
{
    private static PricingLineInput Line(int id, bool taxable, decimal price, int qty, string? name = null)
        => new(id, name ?? $"Item {id}", $"SKU-{id}", taxable, price, qty);

    [Fact]
    public void Calculate_TaxableAndExemptLines_AddsTaxOnlyToTaxableSubtotal()
    {
        var result = PricingEngine.Calculate(
            [Line(1, true, 3500m, 2), Line(2, false, 2400m, 1)],
            discountPercent: 0m,
            taxRatePercent: 10m);

        Assert.Equal(9400m, result.SubtotalKhr);
        Assert.Equal(0m, result.DiscountTotalKhr);
        Assert.Equal(700m, result.TaxTotalKhr);
        Assert.Equal(10100m, result.TotalKhr);
        Assert.Equal(7000m, result.Lines[0].LineTotalKhr);
        Assert.Equal(2400m, result.Lines[1].LineTotalKhr);
    }

    [Fact]
    public void Calculate_OrderDiscount_ReducesTaxableBaseProportionallyAndRounds()
    {
        // Subtotal 9,400; 10% discount = 940; taxable 7,000 * 0.90 = 6,300; tax 10% = 630;
        // total = 9,400 - 940 + 630 = 9,090.
        var result = PricingEngine.Calculate(
            [Line(1, true, 3500m, 2), Line(2, false, 2400m, 1)],
            discountPercent: 10m,
            taxRatePercent: 10m);

        Assert.Equal(9400m, result.SubtotalKhr);
        Assert.Equal(940m, result.DiscountTotalKhr);
        Assert.Equal(630m, result.TaxTotalKhr);
        Assert.Equal(9090m, result.TotalKhr);
        Assert.Equal(10m, result.DiscountPercent);
        Assert.Equal(10m, result.TaxRatePercent);
    }

    [Fact]
    public void Calculate_UsesAwayFromZeroRoundingForHalfRiel()
    {
        // 5 KHR taxable at 10% => 0.5 KHR tax, which rounds away from zero to 1 KHR.
        var result = PricingEngine.Calculate([Line(1, true, 5m, 1)], 0m, 10m);

        Assert.Equal(5m, result.SubtotalKhr);
        Assert.Equal(1m, result.TaxTotalKhr);
        Assert.Equal(6m, result.TotalKhr);
    }

    [Fact]
    public void Calculate_FullDiscount_LeavesZeroTotalAndTax()
    {
        var result = PricingEngine.Calculate([Line(1, true, 1299m, 3)], 100m, 10m);

        Assert.Equal(3897m, result.SubtotalKhr);
        Assert.Equal(3897m, result.DiscountTotalKhr);
        Assert.Equal(0m, result.TaxTotalKhr);
        Assert.Equal(0m, result.TotalKhr);
    }

    [Fact]
    public void Calculate_RoundsUnitPriceBeforeExtendingLines()
    {
        // 1005.5 KHR is rounded to 1006 before multiplying by 3.
        var result = PricingEngine.Calculate([Line(1, false, 1005.5m, 3)], 0m, 10m);

        Assert.Equal(1006m, result.Lines[0].UnitPriceKhr);
        Assert.Equal(3018m, result.Lines[0].LineTotalKhr);
        Assert.Equal(3018m, result.SubtotalKhr);
    }

    [Fact]
    public void Calculate_EmptyCart_ReturnsZeroTotals()
    {
        var result = PricingEngine.Calculate([], 0m, 10m);

        Assert.Empty(result.Lines);
        Assert.Equal(0m, result.SubtotalKhr);
        Assert.Equal(0m, result.TotalKhr);
    }

    [Theory]
    [InlineData(7.70, 4100, 31570)]
    [InlineData(0.01, 4100, 41)]
    [InlineData(10.01, 4100, 41041)]
    public void Money_ToKhr_RoundsToWholeRiel(decimal usd, decimal rate, decimal expected)
    {
        Assert.Equal(expected, Money.ToKhr(usd, rate));
    }

    [Fact]
    public void Money_ToKhr_RoundsHalfRielAwayFromZero()
    {
        Assert.Equal(4121m, Money.ToKhr(1.005m, 4100m)); // 4120.50 => 4121
        Assert.Equal(4100m, Money.ToKhr(0.9999m, 4100m)); // 4099.59 => 4100
    }

    [Fact]
    public void Money_ToUsd_RoundsToCents()
    {
        Assert.Equal(0.10m, Money.ToUsd(430m, 4100m));   // 0.104878... => 0.10
        Assert.Equal(7.70m, Money.ToUsd(31570m, 4100m));
        Assert.Equal(0.01m, Money.ToUsd(41m, 4100m));    // 0.01 exactly
        Assert.Equal(0m, Money.ToUsd(100m, 0m));         // defensive: never divide by zero
    }

    [Fact]
    public void Money_RoundingHelpers_UseAwayFromZero()
    {
        Assert.Equal(1.01m, Money.RoundUsd(1.005m));
        Assert.Equal(1.02m, Money.RoundUsd(1.015m));
        Assert.Equal(3m, Money.RoundKhr(2.5m));
        Assert.Equal(3.5714m, Money.RoundRate(3.57144m));
        Assert.Equal(12.35m, Money.RoundPercent(12.345m));
    }
}
