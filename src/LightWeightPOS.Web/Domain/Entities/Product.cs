namespace LightWeightPOS.Domain.Entities;

public sealed class Product
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;
    public string Sku { get; set; } = string.Empty;
    public string Barcode { get; set; } = string.Empty;

    public int CategoryId { get; set; }
    public Category Category { get; set; } = null!;

    /// <summary>Optional home branch. Null means the product is shared across all branches.</summary>
    public long? BranchId { get; set; }
    public Branch? Branch { get; set; }

    /// <summary>Selling price in KHR (whole riel), the base currency of the store.</summary>
    public decimal UnitPrice { get; set; }

    /// <summary>Landed cost in KHR (whole riel). Visible to managers/administrators only in the UI.</summary>
    public decimal CostPrice { get; set; }

    /// <summary>Whether the store tax rate applies to this product.</summary>
    public bool IsTaxable { get; set; }

    /// <summary>Current on-hand units. Changed only through inventory adjustments and completed sales.</summary>
    public int StockQuantity { get; set; }

    /// <summary>Stock at or below this level is reported as low stock.</summary>
    public int ReorderThreshold { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAtUtc { get; set; }
    public DateTime? UpdatedAtUtc { get; set; }

    /// <summary>Optional image path (relative to wwwroot) shown on checkout product cards.</summary>
    public string? ImagePath { get; set; }

    /// <summary>SQL Server rowversion used as an optimistic concurrency token.</summary>
    public byte[] RowVersion { get; set; } = [];

    public ICollection<StockAdjustment> StockAdjustments { get; set; } = new List<StockAdjustment>();
}
