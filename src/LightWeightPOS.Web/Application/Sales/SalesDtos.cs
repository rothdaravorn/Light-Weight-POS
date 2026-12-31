using LightWeightPOS.Application.Common;
using LightWeightPOS.Domain.Enums;

namespace LightWeightPOS.Application.Sales;

public sealed class SalesFilter
{
    public string? Search { get; set; }
    public DateTime? FromDate { get; set; }
    public DateTime? ToDate { get; set; }
    public PaymentMethod? PaymentMethod { get; set; }
    public long? BranchId { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 12;
}

public sealed record SaleListItem(
    long Id,
    string ReceiptNumber,
    DateTime CreatedAtUtc,
    string CreatedAtLocal,
    string CashierName,
    int ItemCount,
    PaymentMethod PaymentMethod,
    CurrencyCode PaymentCurrency,
    decimal TotalKhr,
    decimal TotalUsd,
    string? BranchName = null);

public sealed class SalesIndexData
{
    public required PagedResult<SaleListItem> Sales { get; init; }
    public decimal TotalMatchingKhr { get; init; }
    public decimal TotalMatchingUsd { get; init; }
    public int TotalMatchingCount { get; init; }
}

public sealed record ReceiptItemData(
    string ProductName,
    string Sku,
    int Quantity,
    decimal UnitPriceKhr,
    decimal LineTotalKhr,
    bool IsTaxable);

public sealed record ReceiptPaymentData(
    PaymentMethod Method,
    PaymentStatus Status,
    CurrencyCode Currency,
    string Provider,
    string? ExternalReference,
    decimal AmountKhr,
    decimal AmountUsd,
    decimal AmountTendered,
    decimal ChangeAmount,
    decimal ChangeAmountKhr,
    decimal ChangeAmountUsd,
    decimal ExchangeRateKhrPerUsd,
    string PaidAtLocal);

public sealed class ReceiptData
{
    public long SaleId { get; init; }
    public string ReceiptNumber { get; init; } = string.Empty;
    public DateTime CreatedAtUtc { get; init; }
    public string CreatedAtLocal { get; init; } = string.Empty;
    public string CashierName { get; init; } = string.Empty;

    public string StoreName { get; init; } = string.Empty;
    public string StoreAddress { get; init; } = string.Empty;
    public string StorePhone { get; init; } = string.Empty;
    public string ReceiptFooter { get; init; } = string.Empty;
    public string? LogoPath { get; init; }
    public string? BranchName { get; init; }

    public IReadOnlyList<ReceiptItemData> Items { get; init; } = [];
    public decimal SubtotalKhr { get; init; }
    public decimal SubtotalUsd { get; init; }
    public decimal DiscountPercent { get; init; }
    public decimal DiscountTotalKhr { get; init; }
    public decimal DiscountTotalUsd { get; init; }
    public decimal TaxRatePercent { get; init; }
    public decimal TaxTotalKhr { get; init; }
    public decimal TaxTotalUsd { get; init; }
    public decimal TotalKhr { get; init; }
    public decimal TotalUsd { get; init; }
    public decimal ExchangeRateKhrPerUsd { get; init; }
    public ReceiptPaymentData Payment { get; init; } = null!;
}
