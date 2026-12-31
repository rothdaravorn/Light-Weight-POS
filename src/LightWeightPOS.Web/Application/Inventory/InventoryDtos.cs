using LightWeightPOS.Application.Common;
using LightWeightPOS.Application.Checkout;

namespace LightWeightPOS.Application.Inventory;

public static class InventoryReasons
{
    public const string OpeningStock = "Opening stock";

    public static readonly string[] Manual =
    [
        "Stock received",
        "Stock count correction",
        "Customer return",
        "Damaged goods",
        "Expired goods",
        "Return to supplier",
        "Theft or loss",
        "Other"
    ];
}

public sealed class InventoryFilter
{
    public string? Search { get; set; }
    public long? BranchId { get; set; }
    public bool LowStockOnly { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 12;
}

public sealed record InventoryRow(
    int ProductId,
    string Name,
    string Sku,
    string Barcode,
    string CategoryName,
    int StockQuantity,
    int ReorderThreshold,
    decimal UnitPriceKhr,
    decimal CostPriceKhr,
    bool IsActive,
    string StockStatus,
    string? BranchName = null);

public sealed record AdjustmentRow(
    long Id,
    DateTime CreatedAtUtc,
    string CreatedAtLocal,
    int ProductId,
    string ProductName,
    string ProductSku,
    int QuantityChange,
    int StockBefore,
    int StockAfter,
    string Reason,
    string? Note,
    string AdjustedBy);

public sealed record InventoryOverview(
    PagedResult<InventoryRow> Items,
    int ActiveProductCount,
    int LowStockCount,
    int OutOfStockCount,
    decimal InventoryValueAtCostKhr,
    IReadOnlyList<AdjustmentRow> RecentAdjustments);

public sealed record ProductStockInfo(int ProductId, string Name, string Sku, int StockQuantity, int ReorderThreshold, bool IsActive);

public sealed class StockAdjustmentCommand
{
    public int ProductId { get; set; }
    public int QuantityChange { get; set; }
    public string Reason { get; set; } = string.Empty;
    public string? Note { get; set; }
}

public sealed record StockAdjustmentResult(
    long AdjustmentId,
    int ProductId,
    string ProductName,
    int StockBefore,
    int StockAfter,
    int QuantityChange,
    string Reason);
