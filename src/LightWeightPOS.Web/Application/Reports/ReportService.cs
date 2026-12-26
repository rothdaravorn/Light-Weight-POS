using System.Globalization;
using LightWeightPOS.Application.Common;
using LightWeightPOS.Domain.Entities;
using LightWeightPOS.Domain.Enums;
using LightWeightPOS.Infrastructure.Data;
using LightWeightPOS.Infrastructure.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LightWeightPOS.Application.Reports;

/// <summary>
/// Read-only analytics. Sales are loaded for the requested local-date window and grouped in
/// memory so business dates always follow the store's time zone, including month boundaries.
/// This is sized for a neighborhood mart (tens of thousands of sales per year); for very large
/// datasets the same shapes can be moved to indexed views or SQL aggregates.
/// </summary>
public sealed class ReportService
{
    private readonly ApplicationDbContext _db;
    private readonly TimeProvider _timeProvider;
    private readonly StoreOptions _storeOptions;

    public ReportService(ApplicationDbContext db, TimeProvider timeProvider, IOptions<StoreOptions> storeOptions)
    {
        _db = db;
        _timeProvider = timeProvider;
        _storeOptions = storeOptions.Value;
    }

    public async Task<DashboardReport> GetDashboardAsync(CancellationToken cancellationToken = default)
    {
        var utcNow = _timeProvider.GetUtcNow().UtcDateTime;
        var timeZone = TimeZoneHelper.Resolve(_storeOptions.TimeZoneId);
        var localNow = TimeZoneHelper.ToLocal(utcNow, timeZone);
        var localToday = localNow.Date;

        var monthStart = new DateTime(localToday.Year, localToday.Month, 1);
        var nextMonthStart = monthStart.AddMonths(1);
        var dailyStart = localToday.AddDays(-13);
        var monthlyStart = monthStart.AddMonths(-11);
        var overallStart = dailyStart < monthlyStart ? dailyStart : monthlyStart;

        var startUtc = TimeZoneHelper.ToUtc(overallStart, timeZone);
        var endUtc = TimeZoneHelper.ToUtc(nextMonthStart, timeZone);

        var sales = await LoadSalesAsync(startUtc, endUtc, cancellationToken);
        var localSales = sales.Select(s => (Sale: s, LocalTime: TimeZoneHelper.ToLocal(s.CreatedAtUtc, timeZone))).ToList();

        var todaySales = localSales.Where(s => s.LocalTime.Date == localToday).ToList();
        var monthSales = localSales.Where(s => s.LocalTime >= monthStart && s.LocalTime < nextMonthStart).ToList();

        var kpis = new DashboardKpis(
            Money.RoundUsd(todaySales.Sum(s => s.Sale.TotalUsd)),
            todaySales.Count,
            Money.RoundUsd(monthSales.Sum(s => s.Sale.SubtotalUsd)),
            Money.RoundUsd(monthSales.Sum(s => s.Sale.DiscountTotalUsd)),
            Money.RoundUsd(monthSales.Sum(s => s.Sale.TaxTotalUsd)),
            Money.RoundUsd(monthSales.Sum(s => s.Sale.TotalUsd)),
            monthSales.Count,
            monthSales.Count == 0 ? 0m : Money.RoundUsd(monthSales.Sum(s => s.Sale.TotalUsd) / monthSales.Count));

        var dailySales = new List<DailySalesPoint>(14);
        for (var i = 0; i < 14; i++)
        {
            var day = dailyStart.AddDays(i);
            var daySales = localSales.Where(s => s.LocalTime.Date == day).ToList();
            dailySales.Add(new DailySalesPoint(
                day,
                day.ToString("ddd d", CultureInfo.InvariantCulture),
                Money.RoundUsd(daySales.Sum(s => s.Sale.TotalUsd)),
                Money.RoundUsd(daySales.Sum(s => s.Sale.SubtotalUsd)),
                daySales.Count));
        }

        var monthlySales = new List<MonthlySalesPoint>(12);
        for (var i = 0; i < 12; i++)
        {
            var month = monthlyStart.AddMonths(i);
            var monthEnd = month.AddMonths(1);
            var monthGroup = localSales.Where(s => s.LocalTime >= month && s.LocalTime < monthEnd).ToList();
            monthlySales.Add(new MonthlySalesPoint(
                month.Year,
                month.Month,
                month.ToString("MMM yy", CultureInfo.InvariantCulture),
                Money.RoundUsd(monthGroup.Sum(s => s.Sale.TotalUsd)),
                monthGroup.Count));
        }

        var monthEntities = monthSales.Select(s => s.Sale).ToList();
        var (lowStock, outOfStock) = await GetStockAlertCountsAsync(cancellationToken);

        return new DashboardReport
        {
            GeneratedAtLocalLabel = localNow.ToString("dd MMM yyyy, HH:mm", CultureInfo.InvariantCulture),
            LocalTodayLabel = localToday.ToString("dddd, dd MMMM yyyy", CultureInfo.InvariantCulture),
            MonthLabel = monthStart.ToString("MMMM yyyy", CultureInfo.InvariantCulture),
            Kpis = kpis,
            DailySales = dailySales,
            MonthlySales = monthlySales,
            TopItems = BuildTopItems(monthEntities),
            PaymentMix = BuildPaymentMix(monthEntities),
            LowStockCount = lowStock,
            OutOfStockCount = outOfStock
        };
    }

    public async Task<RangeReport> GetRangeAsync(DateTime fromDate, DateTime toDate, CancellationToken cancellationToken = default)
    {
        var timeZone = TimeZoneHelper.Resolve(_storeOptions.TimeZoneId);
        var fromLocal = fromDate.Date;
        var toLocal = toDate.Date;

        if (fromLocal > toLocal)
        {
            throw new ArgumentException("The start date must be on or before the end date.");
        }

        if ((toLocal - fromLocal).TotalDays > 366)
        {
            throw new ArgumentException("Choose a date range of 366 days or less.");
        }

        var (startUtc, endUtc) = TimeZoneHelper.LocalDateRange(fromLocal, toLocal, timeZone);
        var sales = await LoadSalesAsync(startUtc, endUtc, cancellationToken);
        var localSales = sales.Select(s => (Sale: s, LocalTime: TimeZoneHelper.ToLocal(s.CreatedAtUtc, timeZone))).ToList();

        var dailyRows = new List<DailyRangeRow>();
        for (var day = fromLocal; day <= toLocal; day = day.AddDays(1))
        {
            var daySales = localSales.Where(s => s.LocalTime.Date == day).ToList();
            var gross = Money.RoundUsd(daySales.Sum(s => s.Sale.SubtotalUsd));
            var discount = Money.RoundUsd(daySales.Sum(s => s.Sale.DiscountTotalUsd));
            var tax = Money.RoundUsd(daySales.Sum(s => s.Sale.TaxTotalUsd));
            var total = Money.RoundUsd(daySales.Sum(s => s.Sale.TotalUsd));
            dailyRows.Add(new DailyRangeRow(
                day,
                day.ToString("dd MMM yyyy", CultureInfo.InvariantCulture),
                day.ToString("ddd", CultureInfo.InvariantCulture),
                daySales.Count,
                gross,
                discount,
                Money.RoundUsd(gross - discount),
                tax,
                total));
        }

        var entities = localSales.Select(s => s.Sale).ToList();
        var grossSales = Money.RoundUsd(entities.Sum(s => s.SubtotalUsd));
        var discounts = Money.RoundUsd(entities.Sum(s => s.DiscountTotalUsd));
        var netSales = Money.RoundUsd(grossSales - discounts);
        var totalCollected = Money.RoundUsd(entities.Sum(s => s.TotalUsd));
        var (lowStock, outOfStock) = await GetStockAlertCountsAsync(cancellationToken);

        return new RangeReport
        {
            FromDate = fromLocal,
            ToDate = toLocal,
            FromLabel = fromLocal.ToString("dd MMM yyyy", CultureInfo.InvariantCulture),
            ToLabel = toLocal.ToString("dd MMM yyyy", CultureInfo.InvariantCulture),
            Transactions = entities.Count,
            GrossSalesUsd = grossSales,
            DiscountsUsd = discounts,
            NetSalesUsd = netSales,
            TaxUsd = Money.RoundUsd(entities.Sum(s => s.TaxTotalUsd)),
            TotalCollectedUsd = totalCollected,
            AverageSaleUsd = entities.Count == 0 ? 0m : Money.RoundUsd(totalCollected / entities.Count),
            DailyRows = dailyRows,
            TopItems = BuildTopItems(entities),
            PaymentMix = BuildPaymentMix(entities),
            LowStockCount = lowStock,
            OutOfStockCount = outOfStock
        };
    }

    private async Task<List<Sale>> LoadSalesAsync(DateTime startUtc, DateTime endUtc, CancellationToken cancellationToken)
        => await _db.Sales.AsNoTracking()
            .Where(s => s.Status == SaleStatus.Completed && s.CreatedAtUtc >= startUtc && s.CreatedAtUtc < endUtc)
            .Include(s => s.Items)
            .Include(s => s.Payment)
            .ToListAsync(cancellationToken);

    private async Task<(int LowStock, int OutOfStock)> GetStockAlertCountsAsync(CancellationToken cancellationToken)
    {
        var active = _db.Products.AsNoTracking().Where(p => p.IsActive);
        var low = await active.CountAsync(p => p.StockQuantity <= p.ReorderThreshold, cancellationToken);
        var none = await active.CountAsync(p => p.StockQuantity <= 0, cancellationToken);
        return (low, none);
    }

    private static IReadOnlyList<TopItemRow> BuildTopItems(IEnumerable<Sale> sales)
        => sales.SelectMany(s => s.Items)
            .GroupBy(i => new { i.ProductId, i.ProductName, i.Sku })
            .Select(g => new TopItemRow(
                g.Key.ProductId,
                g.Key.ProductName,
                g.Key.Sku,
                g.Sum(i => i.Quantity),
                Money.RoundUsd(g.Sum(i => i.LineTotalUsd))))
            .OrderByDescending(i => i.GrossSalesUsd)
            .ThenByDescending(i => i.QuantitySold)
            .ThenBy(i => i.Name)
            .Take(10)
            .ToList();

    private static IReadOnlyList<PaymentMixRow> BuildPaymentMix(IEnumerable<Sale> sales)
    {
        var payments = sales.Where(s => s.Payment is not null).Select(s => s.Payment!).ToList();
        var rows = new List<PaymentMixRow>(3);

        foreach (var method in new[] { PaymentMethod.Cash, PaymentMethod.Khqr, PaymentMethod.Card })
        {
            var matching = payments.Where(p => p.Method == method).ToList();
            rows.Add(new PaymentMixRow(
                method,
                matching.Count,
                Money.RoundUsd(matching.Sum(p => p.AmountUsd)),
                matching.Count(p => p.Method == PaymentMethod.Cash && p.Currency == CurrencyCode.Usd),
                matching.Count(p => p.Method == PaymentMethod.Cash && p.Currency == CurrencyCode.Khr)));
        }

        return rows;
    }
}
