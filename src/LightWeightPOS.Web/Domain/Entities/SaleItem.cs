namespace LightWeightPOS.Domain.Entities;

/// <summary>
/// Snapshot of a sold line. Name, SKU, price and taxability are captured at sale time so
/// historical receipts never change when the catalogue is edited.
/// </summary>
public sealed class SaleItem
{
    public long Id { get; set; }

    public long SaleId { get; set; }
    public Sale Sale { get; set; } = null!;

    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;

    public string ProductName { get; set; } = string.Empty;
    public string Sku { get; set; } = string.Empty;
    public string Barcode { get; set; } = string.Empty;

    public int Quantity { get; set; }

    /// <summary>Base-currency unit price at sale time, in KHR.</summary>
    public decimal UnitPriceKhr { get; set; }

    /// <summary>Quantity x UnitPriceKhr in KHR. Order-level discount and tax are stored on the Sale.</summary>
    public decimal LineTotalKhr { get; set; }

    public bool IsTaxable { get; set; }
}
