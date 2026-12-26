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
            [Line(1, true, 3.50m, 2), Line(2, false, 2.40m, 1)],
            discountPercent: 0m,
            taxRatePercent: 10m);

        Assert.Equal(9.40m, result.SubtotalUsd);
        Assert.Equal(0m, result.DiscountTotalUsd);
        Assert.Equal(0.70m, result.TaxTotalUsd);
        Assert.Equal(10.10m, result.TotalUsd);
        Assert.Equal(7.00m, result.Lines[0].LineTotalUsd);
        Assert.Equal(2.40m, result.Lines[1].LineTotalUsd);
    }

    [Fact]
    public void Calculate_OrderDiscount_ReducesTaxableBaseProportionallyAndRounds()
    {
        // Subtotal 9.40; 10% discount = 0.94; taxable 7.00 * 0.90 = 6.30; tax 10% = 0.63;
        // total = 9.40 - 0.94 + 0.63 = 9.09.
        var result = PricingEngine.Calculate(
            [Line(1, true, 3.50m, 2), Line(2, false, 2.40m, 1)],
            discountPercent: 10m,
            taxRatePercent: 10m);

        Assert.Equal(9.40m, result.SubtotalUsd);
        Assert.Equal(0.94m, result.DiscountTotalUsd);
        Assert.Equal(0.63m, result.TaxTotalUsd);
        Assert.Equal(9.09m, result.TotalUsd);
        Assert.Equal(10m, result.DiscountPercent);
        Assert.Equal(10m, result.TaxRatePercent);
    }

    [Fact]
    public void Calculate_UsesAwayFromZeroRoundingForHalfCents()
    {
        // 0.05 taxable at 10% => 0.005 tax, which rounds away from zero to 0.01.
        var result = PricingEngine.Calculate([Line(1, true, 0.05m, 1)], 0m, 10m);

        Assert.Equal(0.05m, result.SubtotalUsd);
        Assert.Equal(0.01m, result.TaxTotalUsd);
        Assert.Equal(0.06m, result.TotalUsd);
    }

    [Fact]
    public void Calculate_FullDiscount_LeavesZeroTotalAndTax()
    {
        var result = PricingEngine.Calculate([Line(1, true, 12.99m, 3)], 100m, 10m);

        Assert.Equal(38.97m, result.SubtotalUsd);
        Assert.Equal(38.97m, result.DiscountTotalUsd);
        Assert.Equal(0.00m, result.TaxTotalUsd);
        Assert.Equal(0m, result.TotalUsd);
    }

    [Fact]
    public void Calculate_RoundsUnitPriceBeforeExtendingLines()
    {
        // 1.005 is rounded to 1.01 before multiplying by 3.
        var result = PricingEngine.Calculate([Line(1, false, 1.005m, 3)], 0m, 10m);

        Assert.Equal(1.01m, result.Lines[0].UnitPriceUsd);
        Assert.Equal(3.03m, result.Lines[0].LineTotalUsd);
        Assert.Equal(3.03m, result.SubtotalUsd);
    }

    [Fact]
    public void Calculate_EmptyCart_ReturnsZeroTotals()
    {
        var result = PricingEngine.Calculate([], 0m, 10m);

        Assert.Empty(result.Lines);
        Assert.Equal(0m, result.SubtotalUsd);
        Assert.Equal(0m, result.TotalUsd);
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
