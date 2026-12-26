using LightWeightPOS.Application.Reports;
using LightWeightPOS.Domain.Entities;
using LightWeightPOS.Domain.Enums;
using LightWeightPOS.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace LightWeightPOS.Tests;

public sealed class ReportServiceTests
{
    private sealed class Fixture : IDisposable
    {
        public ApplicationDbContext Db { get; }
        public FixedTimeProvider Clock { get; }
        public ReportService Reports { get; }

        public Category Pantry { get; } = new() { Name = "Pantry" };
        public Product Rice { get; }
        public Product Eggs { get; }
        public Product Milk { get; }
        public Product Inactive { get; }

        public Fixture(string timeZoneId, DateTimeOffset now)
        {
            Db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase($"reports-{Guid.NewGuid()}")
                .Options);
            Clock = new FixedTimeProvider(now);

            var created = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            Pantry.CreatedAtUtc = created;
            Rice = Product("Thai Jasmine Rice 5kg", "RICE-5", 3.50m, stock: 3, reorder: 2, created);
            Eggs = Product("Farm Eggs 10 pcs", "FRS-EGG-010", 2.40m, stock: 2, reorder: 2, created);
            Milk = Product("Fresh Milk 1L", "DRY-MILK-01", 2.00m, stock: 0, reorder: 1, created);
            Inactive = Product("Discontinued Item", "OLD-1", 1.00m, stock: 0, reorder: 5, created, active: false);

            Db.AddRange(
                new StoreSettings { StoreName = "Borey Mart", UpdatedAtUtc = created },
                Pantry, Rice, Eggs, Milk, Inactive);
            Db.SaveChanges();

            Reports = new ReportService(Db, Clock, TestOptions.Store(timeZoneId));
        }

        private Product Product(string name, string sku, decimal price, int stock, int reorder, DateTime created, bool active = true)
            => new()
            {
                Name = name,
                Sku = sku,
                Barcode = "8850001" + sku,
                Category = Pantry,
                UnitPrice = price,
                CostPrice = 1m,
                IsTaxable = true,
                StockQuantity = stock,
                ReorderThreshold = reorder,
                IsActive = active,
                CreatedAtUtc = created
            };

        public Sale AddSale(
            DateTime createdAtUtc,
            decimal subtotal,
            decimal discount,
            decimal tax,
            decimal total,
            PaymentMethod method,
            CurrencyCode currency,
            params (Product Product, int Quantity, decimal LineTotal)[] lines)
        {
            var sale = new Sale
            {
                ReceiptNumber = $"BM-{createdAtUtc:yyyyMMddHHmmssfff}-{Guid.NewGuid():N}"[..32],
                CheckoutToken = Guid.NewGuid(),
                CashierId = "cashier-1",
                CreatedAtUtc = createdAtUtc,
                Status = SaleStatus.Completed,
                SubtotalUsd = subtotal,
                DiscountPercent = 0m,
                DiscountTotalUsd = discount,
                TaxRatePercent = 10m,
                TaxTotalUsd = tax,
                TotalUsd = total,
                TotalKhr = Math.Round(total * 4100m, 0, MidpointRounding.AwayFromZero),
                ExchangeRateKhrPerUsd = 4100m,
                Payment = new Payment
                {
                    Method = method,
                    Status = PaymentStatus.Captured,
                    Currency = currency,
                    Provider = method == PaymentMethod.Cash ? "cash" : method == PaymentMethod.Khqr ? "KHQR dynamic (manual confirmation)" : "Standalone card terminal (manual entry)",
                    AmountUsd = total,
                    AmountTendered = total,
                    ChangeAmount = 0m,
                    ChangeAmountUsd = 0m,
                    ExchangeRateKhrPerUsd = 4100m,
                    PaidAtUtc = createdAtUtc
                }
            };

            foreach (var (product, quantity, lineTotal) in lines)
            {
                sale.Items.Add(new SaleItem
                {
                    ProductId = product.Id,
                    ProductName = product.Name,
                    Sku = product.Sku,
                    Barcode = product.Barcode,
                    Quantity = quantity,
                    UnitPriceUsd = Math.Round(lineTotal / quantity, 2, MidpointRounding.AwayFromZero),
                    LineTotalUsd = lineTotal,
                    IsTaxable = product.IsTaxable
                });
            }

            Db.Sales.Add(sale);
            return sale;
        }

        public void AddVoidedSale(DateTime createdAtUtc, decimal total)
        {
            var sale = new Sale
            {
                ReceiptNumber = $"VOID-{Guid.NewGuid():N}"[..32],
                CheckoutToken = Guid.NewGuid(),
                CashierId = "cashier-1",
                CreatedAtUtc = createdAtUtc,
                Status = SaleStatus.Voided,
                SubtotalUsd = total,
                TotalUsd = total,
                TotalKhr = total * 4100m,
                ExchangeRateKhrPerUsd = 4100m
            };
            Db.Sales.Add(sale);
        }

        public void Dispose() => Db.Dispose();
    }

    private static Fixture JuneFixture(string timeZoneId = "UTC")
    {
        var fx = new Fixture(timeZoneId, new DateTimeOffset(2026, 6, 15, 12, 0, 0, TimeSpan.Zero));

        // Today (local 15 Jun): 09:00 and 10:00.
        fx.AddSale(new DateTime(2026, 6, 15, 9, 0, 0, DateTimeKind.Utc), 9.40m, 0.94m, 0.63m, 9.09m,
            PaymentMethod.Cash, CurrencyCode.Usd, (fx.Rice, 2, 7.00m), (fx.Eggs, 1, 2.40m));
        fx.AddSale(new DateTime(2026, 6, 15, 10, 0, 0, DateTimeKind.Utc), 8.30m, 0m, 0.35m, 8.65m,
            PaymentMethod.Khqr, CurrencyCode.Khr, (fx.Rice, 1, 3.50m), (fx.Eggs, 2, 4.80m));

        // Yesterday late evening: 14 Jun 23:00.
        fx.AddSale(new DateTime(2026, 6, 14, 23, 0, 0, DateTimeKind.Utc), 2.00m, 0m, 0.20m, 2.20m,
            PaymentMethod.Card, CurrencyCode.Usd, (fx.Milk, 1, 2.00m));

        // Earlier in June.
        fx.AddSale(new DateTime(2026, 6, 1, 5, 0, 0, DateTimeKind.Utc), 3.50m, 0m, 0.35m, 3.85m,
            PaymentMethod.Cash, CurrencyCode.Khr, (fx.Rice, 1, 3.50m));

        // Previous month (still inside the 12-month chart window).
        fx.AddSale(new DateTime(2026, 5, 31, 23, 30, 0, DateTimeKind.Utc), 6.00m, 0m, 0.60m, 6.60m,
            PaymentMethod.Cash, CurrencyCode.Usd, (fx.Milk, 3, 6.00m));

        // Voided sales must never count.
        fx.AddVoidedSale(new DateTime(2026, 6, 15, 11, 0, 0, DateTimeKind.Utc), 99.00m);

        fx.Db.SaveChanges();
        return fx;
    }

    [Fact]
    public async Task Dashboard_ComputesTodayMonthDailyMonthlyTopItemsPaymentMixAndStockAlerts()
    {
        using var fx = JuneFixture();

        var report = await fx.Reports.GetDashboardAsync();

        // Today KPI.
        Assert.Equal(17.74m, report.Kpis.TodayTotalUsd);
        Assert.Equal(2, report.Kpis.TodayTransactions);

        // Month KPIs.
        Assert.Equal(23.20m, report.Kpis.MonthGrossUsd);
        Assert.Equal(0.94m, report.Kpis.MonthDiscountsUsd);
        Assert.Equal(1.53m, report.Kpis.MonthTaxUsd);
        Assert.Equal(23.79m, report.Kpis.MonthTotalUsd);
        Assert.Equal(4, report.Kpis.MonthTransactions);
        Assert.Equal(5.95m, report.Kpis.MonthAverageSaleUsd); // 23.79 / 4 = 5.9475

        // Labels use local date.
        Assert.Equal("Monday, 15 June 2026", report.LocalTodayLabel);
        Assert.Equal("June 2026", report.MonthLabel);

        // 14-day chart ends today.
        Assert.Equal(14, report.DailySales.Count);
        var today = report.DailySales[^1];
        Assert.Equal(new DateTime(2026, 6, 15), today.Date);
        Assert.Equal(17.74m, today.TotalUsd);
        Assert.Equal(17.70m, today.GrossUsd);
        Assert.Equal(2, today.Transactions);
        var yesterday = report.DailySales[^2];
        Assert.Equal(new DateTime(2026, 6, 14), yesterday.Date);
        Assert.Equal(2.20m, yesterday.TotalUsd);
        Assert.Equal(1, yesterday.Transactions);
        Assert.Equal(0m, report.DailySales[0].TotalUsd);

        // 12-month chart ends with the current month.
        Assert.Equal(12, report.MonthlySales.Count);
        Assert.Equal((2026, 6, "Jun 26", 23.79m, 4), (report.MonthlySales[^1].Year, report.MonthlySales[^1].Month, report.MonthlySales[^1].MonthLabel, report.MonthlySales[^1].TotalUsd, report.MonthlySales[^1].Transactions));
        Assert.Equal((2026, 5, "May 26", 6.60m, 1), (report.MonthlySales[^2].Year, report.MonthlySales[^2].Month, report.MonthlySales[^2].MonthLabel, report.MonthlySales[^2].TotalUsd, report.MonthlySales[^2].Transactions));

        // Top items for the current month, highest gross first.
        Assert.Collection(report.TopItems,
            i => { Assert.Equal("Thai Jasmine Rice 5kg", i.Name); Assert.Equal(4, i.QuantitySold); Assert.Equal(14.00m, i.GrossSalesUsd); },
            i => { Assert.Equal("Farm Eggs 10 pcs", i.Name); Assert.Equal(3, i.QuantitySold); Assert.Equal(7.20m, i.GrossSalesUsd); },
            i => { Assert.Equal("Fresh Milk 1L", i.Name); Assert.Equal(1, i.QuantitySold); Assert.Equal(2.00m, i.GrossSalesUsd); });

        // Payment mix for the current month.
        Assert.Equal(3, report.PaymentMix.Count);
        var cash = report.PaymentMix.Single(p => p.Method == PaymentMethod.Cash);
        Assert.Equal(2, cash.Count);
        Assert.Equal(12.94m, cash.TotalUsd);
        Assert.Equal(1, cash.CashUsdCount);
        Assert.Equal(1, cash.CashKhrCount);
        var khqr = report.PaymentMix.Single(p => p.Method == PaymentMethod.Khqr);
        Assert.Equal(1, khqr.Count);
        Assert.Equal(8.65m, khqr.TotalUsd);
        var card = report.PaymentMix.Single(p => p.Method == PaymentMethod.Card);
        Assert.Equal(1, card.Count);
        Assert.Equal(2.20m, card.TotalUsd);

        // Active low/out-of-stock counts exclude inactive products; out-of-stock also counts as low.
        Assert.Equal(2, report.LowStockCount);
        Assert.Equal(1, report.OutOfStockCount);
    }

    [Fact]
    public async Task Range_ComputesPeriodTotalsAndEveryDailyRowIncludingZeroDays()
    {
        using var fx = JuneFixture();

        var report = await fx.Reports.GetRangeAsync(new DateTime(2026, 6, 1), new DateTime(2026, 6, 15));

        Assert.Equal(new DateTime(2026, 6, 1), report.FromDate);
        Assert.Equal(new DateTime(2026, 6, 15), report.ToDate);
        Assert.Equal("01 Jun 2026", report.FromLabel);
        Assert.Equal("15 Jun 2026", report.ToLabel);
        Assert.Equal(4, report.Transactions);
        Assert.Equal(23.20m, report.GrossSalesUsd);
        Assert.Equal(0.94m, report.DiscountsUsd);
        Assert.Equal(22.26m, report.NetSalesUsd);
        Assert.Equal(1.53m, report.TaxUsd);
        Assert.Equal(23.79m, report.TotalCollectedUsd);
        Assert.Equal(5.95m, report.AverageSaleUsd);

        Assert.Equal(15, report.DailyRows.Count);
        var day1 = report.DailyRows[0];
        Assert.Equal(new DateTime(2026, 6, 1), day1.Date);
        Assert.Equal("01 Jun 2026", day1.DateLabel);
        Assert.Equal("Mon", day1.DayName);
        Assert.Equal(1, day1.Transactions);
        Assert.Equal(3.50m, day1.GrossSalesUsd);
        Assert.Equal(0m, day1.DiscountsUsd);
        Assert.Equal(3.50m, day1.NetSalesUsd);
        Assert.Equal(0.35m, day1.TaxUsd);
        Assert.Equal(3.85m, day1.TotalCollectedUsd);

        var day14 = report.DailyRows.Single(d => d.Date == new DateTime(2026, 6, 14));
        Assert.Equal(2.20m, day14.TotalCollectedUsd);
        var day15 = report.DailyRows.Single(d => d.Date == new DateTime(2026, 6, 15));
        Assert.Equal(2, day15.Transactions);
        Assert.Equal(17.70m, day15.GrossSalesUsd);
        Assert.Equal(0.94m, day15.DiscountsUsd);
        Assert.Equal(16.76m, day15.NetSalesUsd);
        Assert.Equal(0.98m, day15.TaxUsd);
        Assert.Equal(17.74m, day15.TotalCollectedUsd);

        var quietDay = report.DailyRows.Single(d => d.Date == new DateTime(2026, 6, 10));
        Assert.Equal(0, quietDay.Transactions);
        Assert.Equal(0m, quietDay.TotalCollectedUsd);

        // Whole-range aggregates equal the sum of the daily rows.
        Assert.Equal(report.TotalCollectedUsd, report.DailyRows.Sum(d => d.TotalCollectedUsd));
        Assert.Equal(report.GrossSalesUsd, report.DailyRows.Sum(d => d.GrossSalesUsd));
        Assert.Equal(report.DiscountsUsd, report.DailyRows.Sum(d => d.DiscountsUsd));
        Assert.Equal(report.TaxUsd, report.DailyRows.Sum(d => d.TaxUsd));

        Assert.Collection(report.TopItems,
            i => Assert.Equal(("Thai Jasmine Rice 5kg", 4, 14.00m), (i.Name, i.QuantitySold, i.GrossSalesUsd)),
            i => Assert.Equal(("Farm Eggs 10 pcs", 3, 7.20m), (i.Name, i.QuantitySold, i.GrossSalesUsd)),
            i => Assert.Equal(("Fresh Milk 1L", 1, 2.00m), (i.Name, i.QuantitySold, i.GrossSalesUsd)));

        var cash = report.PaymentMix.Single(p => p.Method == PaymentMethod.Cash);
        Assert.Equal(2, cash.Count);
        Assert.Equal(12.94m, cash.TotalUsd);
        Assert.Equal(1, cash.CashUsdCount);
        Assert.Equal(1, cash.CashKhrCount);
        Assert.Equal(2, report.LowStockCount);
        Assert.Equal(1, report.OutOfStockCount);
    }

    [Fact]
    public async Task Range_SingleDay_OnlyIncludesThatLocalDay()
    {
        using var fx = JuneFixture();

        var report = await fx.Reports.GetRangeAsync(new DateTime(2026, 6, 14), new DateTime(2026, 6, 14));

        Assert.Equal(1, report.Transactions);
        Assert.Equal(2.20m, report.TotalCollectedUsd);
        Assert.Equal(2.00m, report.GrossSalesUsd);
        Assert.Equal(0.20m, report.TaxUsd);
        Assert.Equal(2.20m, report.AverageSaleUsd);
        var row = Assert.Single(report.DailyRows);
        Assert.Equal(new DateTime(2026, 6, 14), row.Date);
        Assert.Equal("Sun", row.DayName);
        var item = Assert.Single(report.TopItems);
        Assert.Equal("Fresh Milk 1L", item.Name);
        Assert.Equal(1, report.PaymentMix.Single(p => p.Method == PaymentMethod.Card).Count);
    }

    [Fact]
    public async Task Range_EmptyPeriod_ReturnsZeroKpisAndZeroRows()
    {
        using var fx = JuneFixture();

        var report = await fx.Reports.GetRangeAsync(new DateTime(2026, 1, 1), new DateTime(2026, 1, 3));

        Assert.Equal(0, report.Transactions);
        Assert.Equal(0m, report.GrossSalesUsd);
        Assert.Equal(0m, report.DiscountsUsd);
        Assert.Equal(0m, report.NetSalesUsd);
        Assert.Equal(0m, report.TaxUsd);
        Assert.Equal(0m, report.TotalCollectedUsd);
        Assert.Equal(0m, report.AverageSaleUsd);
        Assert.Equal(3, report.DailyRows.Count);
        Assert.All(report.DailyRows, row => Assert.Equal(0, row.Transactions));
        Assert.Empty(report.TopItems);
        Assert.All(report.PaymentMix, p => Assert.Equal(0, p.Count));
    }

    [Fact]
    public async Task Dashboard_WithNoSales_ReturnsZeroesAndEmptyTopItems()
    {
        using var fx = new Fixture("UTC", new DateTimeOffset(2026, 6, 15, 12, 0, 0, TimeSpan.Zero));

        var report = await fx.Reports.GetDashboardAsync();

        Assert.Equal(0m, report.Kpis.TodayTotalUsd);
        Assert.Equal(0, report.Kpis.TodayTransactions);
        Assert.Equal(0m, report.Kpis.MonthTotalUsd);
        Assert.Equal(0, report.Kpis.MonthTransactions);
        Assert.Equal(0m, report.Kpis.MonthAverageSaleUsd);
        Assert.All(report.DailySales, d => Assert.Equal(0m, d.TotalUsd));
        Assert.All(report.MonthlySales, m => Assert.Equal(0m, m.TotalUsd));
        Assert.Empty(report.TopItems);
        Assert.Equal(3, report.PaymentMix.Count);
        Assert.All(report.PaymentMix, p => Assert.Equal(0, p.Count));
    }

    [Theory]
    [InlineData(2026, 6, 16, 2026, 6, 15)] // start after end
    [InlineData(2024, 1, 1, 2025, 1, 2)]   // 367 days apart
    public async Task Range_InvalidBounds_Throw(int fromYear, int fromMonth, int fromDay, int toYear, int toMonth, int toDay)
    {
        using var fx = JuneFixture();

        await Assert.ThrowsAsync<ArgumentException>(() =>
            fx.Reports.GetRangeAsync(new DateTime(fromYear, fromMonth, fromDay), new DateTime(toYear, toMonth, toDay)));
    }

    [Fact]
    public async Task Range_366DaySpan_IsAccepted()
    {
        using var fx = JuneFixture();
        var from = new DateTime(2025, 1, 1);
        var to = new DateTime(2026, 1, 1); // exactly 365 days apart; inclusive span 366 days

        var report = await fx.Reports.GetRangeAsync(from, to);

        Assert.Equal(366, report.DailyRows.Count);
    }

    [Fact]
    public async Task Reports_GroupByStoreTimeZone_NotUtcCalendar()
    {
        // Phnom Penh is UTC+7. At 12:00 UTC on 15 Jun it is 19:00 local on 15 Jun.
        using var fx = new Fixture("Asia/Phnom_Penh", new DateTimeOffset(2026, 6, 15, 12, 0, 0, TimeSpan.Zero));

        // 16:00 UTC on 15 Jun = 23:00 local on 15 Jun (today).
        fx.AddSale(new DateTime(2026, 6, 15, 16, 0, 0, DateTimeKind.Utc), 3.50m, 0m, 0.35m, 3.85m,
            PaymentMethod.Cash, CurrencyCode.Usd, (fx.Rice, 1, 3.50m));
        // 18:00 UTC on 15 Jun = 01:00 local on 16 Jun (tomorrow local, still future relative to now).
        fx.AddSale(new DateTime(2026, 6, 15, 18, 0, 0, DateTimeKind.Utc), 2.00m, 0m, 0.20m, 2.20m,
            PaymentMethod.Khqr, CurrencyCode.Usd, (fx.Milk, 1, 2.00m));
        // 17:00 UTC on 14 Jun = 00:00 local on 15 Jun (today local, boundary).
        fx.AddSale(new DateTime(2026, 6, 14, 17, 0, 0, DateTimeKind.Utc), 2.40m, 0m, 0.24m, 2.64m,
            PaymentMethod.Card, CurrencyCode.Usd, (fx.Eggs, 1, 2.40m));
        fx.Db.SaveChanges();

        var dashboard = await fx.Reports.GetDashboardAsync();
        Assert.Equal("Monday, 15 June 2026", dashboard.LocalTodayLabel);
        Assert.Equal(2, dashboard.Kpis.TodayTransactions);
        Assert.Equal(6.49m, dashboard.Kpis.TodayTotalUsd); // 3.85 + 2.64; the 18:00 UTC sale is local tomorrow
        Assert.Equal(3, dashboard.Kpis.MonthTransactions);
        Assert.Equal(8.69m, dashboard.Kpis.MonthTotalUsd);

        var day15 = await fx.Reports.GetRangeAsync(new DateTime(2026, 6, 15), new DateTime(2026, 6, 15));
        Assert.Equal(2, day15.Transactions);
        Assert.Equal(6.49m, day15.TotalCollectedUsd);
        Assert.Equal(5.90m, day15.GrossSalesUsd);
        Assert.Equal(2, day15.TopItems.Count);
        Assert.DoesNotContain(day15.TopItems, i => i.Name == "Fresh Milk 1L");

        var day16 = await fx.Reports.GetRangeAsync(new DateTime(2026, 6, 16), new DateTime(2026, 6, 16));
        Assert.Equal(1, day16.Transactions);
        Assert.Equal(2.20m, day16.TotalCollectedUsd);
        Assert.Equal("Fresh Milk 1L", Assert.Single(day16.TopItems).Name);
    }
}
