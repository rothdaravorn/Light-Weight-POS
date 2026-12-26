namespace LightWeightPOS.Application.Reports;

public sealed record DashboardKpis(
    decimal TodayTotalUsd,
    int TodayTransactions,
    decimal MonthGrossUsd,
    decimal MonthDiscountsUsd,
    decimal MonthTaxUsd,
    decimal MonthTotalUsd,
    int MonthTransactions,
    decimal MonthAverageSaleUsd);

public sealed record DailySalesPoint(DateTime Date, string DayLabel, decimal TotalUsd, decimal GrossUsd, int Transactions);

public sealed record MonthlySalesPoint(int Year, int Month, string MonthLabel, decimal TotalUsd, int Transactions);

public sealed record TopItemRow(int ProductId, string Name, string Sku, int QuantitySold, decimal GrossSalesUsd);

public sealed record PaymentMixRow(
    Domain.Enums.PaymentMethod Method,
    int Count,
    decimal TotalUsd,
    int CashUsdCount,
    int CashKhrCount);

public sealed class DashboardReport
{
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
    decimal GrossSalesUsd,
    decimal DiscountsUsd,
    decimal NetSalesUsd,
    decimal TaxUsd,
    decimal TotalCollectedUsd);

public sealed class RangeReport
{
    public DateTime FromDate { get; init; }
    public DateTime ToDate { get; init; }
    public string FromLabel { get; init; } = string.Empty;
    public string ToLabel { get; init; } = string.Empty;
    public int Transactions { get; init; }
    public decimal GrossSalesUsd { get; init; }
    public decimal DiscountsUsd { get; init; }
    public decimal NetSalesUsd { get; init; }
    public decimal TaxUsd { get; init; }
    public decimal TotalCollectedUsd { get; init; }
    public decimal AverageSaleUsd { get; init; }
    public IReadOnlyList<DailyRangeRow> DailyRows { get; init; } = [];
    public IReadOnlyList<TopItemRow> TopItems { get; init; } = [];
    public IReadOnlyList<PaymentMixRow> PaymentMix { get; init; } = [];
    public int LowStockCount { get; init; }
    public int OutOfStockCount { get; init; }
}
