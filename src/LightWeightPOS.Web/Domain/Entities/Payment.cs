using LightWeightPOS.Domain.Enums;

namespace LightWeightPOS.Domain.Entities;

public sealed class Payment
{
    public long Id { get; set; }

    public long SaleId { get; set; }
    public Sale Sale { get; set; } = null!;

    public PaymentMethod Method { get; set; }
    public PaymentStatus Status { get; set; } = PaymentStatus.Captured;

    /// <summary>Currency actually tendered / charged (USD or KHR).</summary>
    public CurrencyCode Currency { get; set; }

    /// <summary>Integration name, e.g. "cash", "KHQR dynamic (manual confirmation)" or a future gateway name.</summary>
    public string Provider { get; set; } = string.Empty;

    /// <summary>Terminal approval code, KHQR bill number or gateway transaction reference.</summary>
    public string? ExternalReference { get; set; }

    /// <summary>EMVCo/KHQR payload generated for QR payments (audit trail).</summary>
    public string? QrPayload { get; set; }

    /// <summary>Revenue value of the payment in KHR (base currency; always the sale total).</summary>
    public decimal AmountKhr { get; set; }

    /// <summary>Revenue value of the payment in USD (derived at the sale exchange rate).</summary>
    public decimal AmountUsd { get; set; }

    /// <summary>Amount handed over by the customer in <see cref="Currency"/>.</summary>
    public decimal AmountTendered { get; set; }

    /// <summary>Change returned in <see cref="Currency"/>.</summary>
    public decimal ChangeAmount { get; set; }

    /// <summary>Change returned, expressed in KHR (base currency).</summary>
    public decimal ChangeAmountKhr { get; set; }

    /// <summary>Change returned, expressed in USD.</summary>
    public decimal ChangeAmountUsd { get; set; }

    public decimal ExchangeRateKhrPerUsd { get; set; }

    public DateTime PaidAtUtc { get; set; }
}
