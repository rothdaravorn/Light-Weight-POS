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

    /// <summary>Branch where the sale was completed. Null only for legacy sales recorded before branches were linked.</summary>
    public long? BranchId { get; set; }
    public Branch? Branch { get; set; }

    public DateTime CreatedAtUtc { get; set; }
    public SaleStatus Status { get; set; } = SaleStatus.Completed;

    /// <summary>Merchandise subtotal in KHR (base currency), before order-level discount and before tax.</summary>
    public decimal SubtotalKhr { get; set; }
    public decimal DiscountPercent { get; set; }

    /// <summary>Order discount amount in KHR (base currency).</summary>
    public decimal DiscountTotalKhr { get; set; }

    public decimal TaxRatePercent { get; set; }

    /// <summary>Tax amount in KHR (base currency).</summary>
    public decimal TaxTotalKhr { get; set; }

    /// <summary>Final amount charged in KHR (base currency): subtotal - discount + tax.</summary>
    public decimal TotalKhr { get; set; }

    /// <summary>USD equivalent of <see cref="SubtotalKhr"/> using the exchange rate captured at sale time.</summary>
    public decimal SubtotalUsd { get; set; }

    /// <summary>USD equivalent of <see cref="DiscountTotalKhr"/> using the exchange rate captured at sale time.</summary>
    public decimal DiscountTotalUsd { get; set; }

    /// <summary>USD equivalent of <see cref="TaxTotalKhr"/> using the exchange rate captured at sale time.</summary>
    public decimal TaxTotalUsd { get; set; }

    /// <summary>USD equivalent of <see cref="TotalKhr"/> using the exchange rate captured at sale time.</summary>
    public decimal TotalUsd { get; set; }

    public decimal ExchangeRateKhrPerUsd { get; set; }

    public ICollection<SaleItem> Items { get; set; } = new List<SaleItem>();
    public Payment? Payment { get; set; }
}
