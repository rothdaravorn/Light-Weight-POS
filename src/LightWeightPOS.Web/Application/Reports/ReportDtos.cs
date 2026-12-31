using LightWeightPOS.Application.Branches;

namespace LightWeightPOS.Application.Reports;

public sealed record DashboardKpis(
    decimal TodayTotalKhr,
    decimal TodayTotalUsd,
    int TodayTransactions,
    decimal MonthGrossKhr,
    decimal MonthGrossUsd,
    decimal MonthDiscountsKhr,
    decimal MonthDiscountsUsd,
    decimal MonthTaxKhr,
    decimal MonthTaxUsd,
    decimal MonthTotalKhr,
    decimal MonthTotalUsd,
    int MonthTransactions,
    decimal MonthAverageSaleKhr,
    decimal MonthAverageSaleUsd);

public sealed record DailySalesPoint(
    DateTime Date,
    string DayLabel,
    decimal TotalKhr,
    decimal TotalUsd,
    decimal GrossKhr,
    decimal GrossUsd,
    int Transactions);

public sealed record MonthlySalesPoint(
    int Year,
    int Month,
    string MonthLabel,
    decimal TotalKhr,
    decimal TotalUsd,
    int Transactions);

public sealed record TopItemRow(
    int ProductId,
    string Name,
    string Sku,
    int QuantitySold,
    decimal GrossSalesKhr,
    decimal GrossSalesUsd);

public sealed record PaymentMixRow(
    Domain.Enums.PaymentMethod Method,
    int Count,
    decimal TotalKhr,
    decimal TotalUsd,
    int CashUsdCount,
    int CashKhrCount);

public sealed class DashboardReport
{
    public long? BranchFilterId { get; set; }
    public string? BranchFilterName { get; set; }
    public IReadOnlyList<BranchOption> Branches { get; set; } = [];
    public string GeneratedAtLocalLabel { get; init; } = string.Empty;
    public string LocalTodayLabel { get; init; } = string.Empty;
    public string MonthLabel { get; init; } = string.Empty;
    public DashboardKpis Kpis { get; init; } = null!;
    public IReadOnlyList<DailySalesPoint> DailySales { get; init; } = [];
    public IReadOnlyList<MonthlySalesPoint> MonthlySales { get; init; } = [];
    public IReadOnlyList<TopItemRow> TopItems { get; init; } = [];
    public IReadOnlyList<PaymentMixRow> PaymentMix { get; init; } = [];
    public int LowStockCount { get; init; }
    public int OutOfStockCount { get; init; }
}

public sealed record DailyRangeRow(
    DateTime Date,
    string DateLabel,
    string DayName,
    int Transactions,
    decimal GrossSalesKhr,
    decimal GrossSalesUsd,
    decimal DiscountsKhr,
    decimal DiscountsUsd,
    decimal NetSalesKhr,
    decimal NetSalesUsd,
    decimal TaxKhr,
    decimal TaxUsd,
    decimal TotalCollectedKhr,
    decimal TotalCollectedUsd);

public sealed class RangeReport
{
    public DateTime FromDate { get; init; }
    public DateTime ToDate { get; init; }
    public string FromLabel { get; init; } = string.Empty;
    public string ToLabel { get; init; } = string.Empty;
    public int Transactions { get; init; }
    public decimal GrossSalesKhr { get; init; }
    public decimal GrossSalesUsd { get; init; }
    public decimal DiscountsKhr { get; init; }
    public decimal DiscountsUsd { get; init; }
    public decimal NetSalesKhr { get; init; }
    public decimal NetSalesUsd { get; init; }
    public decimal TaxKhr { get; init; }
    public decimal TaxUsd { get; init; }
    public decimal TotalCollectedKhr { get; init; }
    public decimal TotalCollectedUsd { get; init; }
    public decimal AverageSaleKhr { get; init; }
    public decimal AverageSaleUsd { get; init; }
    public IReadOnlyList<DailyRangeRow> DailyRows { get; init; } = [];
    public IReadOnlyList<TopItemRow> TopItems { get; init; } = [];
    public IReadOnlyList<PaymentMixRow> PaymentMix { get; init; } = [];
    public int LowStockCount { get; init; }
    public int OutOfStockCount { get; init; }
}
