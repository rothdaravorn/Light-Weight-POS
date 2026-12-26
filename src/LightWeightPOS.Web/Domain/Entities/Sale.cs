using LightWeightPOS.Domain.Enums;

namespace LightWeightPOS.Domain.Entities;

public sealed class Sale
{
    public long Id { get; set; }

    public string ReceiptNumber { get; set; } = string.Empty;

    /// <summary>Client-generated idempotency key, unique per completed checkout attempt.</summary>
    public Guid CheckoutToken { get; set; }

    public string CashierId { get; set; } = string.Empty;
    public ApplicationUser Cashier { get; set; } = null!;

    public DateTime CreatedAtUtc { get; set; }
    public SaleStatus Status { get; set; } = SaleStatus.Completed;

    /// <summary>Merchandise subtotal before order-level discount and before tax.</summary>
    public decimal SubtotalUsd { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal DiscountTotalUsd { get; set; }

    public decimal TaxRatePercent { get; set; }
    public decimal TaxTotalUsd { get; set; }

    /// <summary>Final amount charged in USD (subtotal - discount + tax).</summary>
    public decimal TotalUsd { get; set; }

    /// <summary>KHR equivalent of TotalUsd using the exchange rate captured at sale time.</summary>
    public decimal TotalKhr { get; set; }

    public decimal ExchangeRateKhrPerUsd { get; set; }

    public ICollection<SaleItem> Items { get; set; } = new List<SaleItem>();
    public Payment? Payment { get; set; }
}
