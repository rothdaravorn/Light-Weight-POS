namespace LightWeightPOS.Domain.Entities;

/// <summary>Append-only stock movement. Sales and manual adjustments both write a row.</summary>
public sealed class StockAdjustment
{
    public long Id { get; set; }

    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;

    /// <summary>Signed quantity: positive adds stock, negative removes stock.</summary>
    public int QuantityChange { get; set; }
    public int StockBefore { get; set; }
    public int StockAfter { get; set; }

    public string Reason { get; set; } = string.Empty;
    public string? Note { get; set; }

    public string AdjustedByUserId { get; set; } = string.Empty;
    public ApplicationUser AdjustedByUser { get; set; } = null!;

    public DateTime CreatedAtUtc { get; set; }
}
