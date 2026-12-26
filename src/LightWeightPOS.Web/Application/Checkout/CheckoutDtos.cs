using System.ComponentModel.DataAnnotations;
using LightWeightPOS.Application.Common;
using LightWeightPOS.Domain.Enums;

namespace LightWeightPOS.Application.Checkout;

public sealed class CartItemRequest
{
    [Range(1, int.MaxValue, ErrorMessage = "Choose a valid product.")]
    public int ProductId { get; set; }

    [Range(1, 999, ErrorMessage = "Quantity must be between 1 and 999.")]
    public int Quantity { get; set; }
}

public class CheckoutQuoteRequest
{
    [Required]
    [MinLength(1, ErrorMessage = "Add at least one product before continuing.")]
    [MaxLength(100, ErrorMessage = "A sale cannot contain more than 100 lines.")]
    public List<CartItemRequest> Items { get; set; } = [];

    [Range(0, 100, ErrorMessage = "Discount must be between 0 and 100 percent.")]
    public decimal DiscountPercent { get; set; }
}

public sealed class QrPreviewRequest : CheckoutQuoteRequest
{
    public CurrencyCode Currency { get; set; } = CurrencyCode.Usd;

    [StringLength(25, ErrorMessage = "QR bill number must be 25 characters or fewer.")]
    public string? BillNumber { get; set; }
}

public sealed class PaymentRequest
{
    [Required]
    public PaymentMethod Method { get; set; }

    public CurrencyCode Currency { get; set; } = CurrencyCode.Usd;

    public decimal? TenderedAmount { get; set; }

    [StringLength(64, ErrorMessage = "Card reference must be 64 characters or fewer.")]
    public string? CardReference { get; set; }

    [StringLength(25, ErrorMessage = "QR bill number must be 25 characters or fewer.")]
    public string? QrBillNumber { get; set; }
}

public sealed class CheckoutCompleteRequest : CheckoutQuoteRequest
{
    [Required]
    public Guid CheckoutToken { get; set; }

    [Required]
    public PaymentRequest Payment { get; set; } = new();
}

public sealed record CheckoutQuoteItem(
    int ProductId,
    string Name,
    string Sku,
    bool IsTaxable,
    decimal UnitPriceUsd,
    int Quantity,
    int StockQuantity,
    decimal LineTotalUsd);

public sealed record CheckoutQuote(
    IReadOnlyList<CheckoutQuoteItem> Items,
    decimal SubtotalUsd,
    decimal DiscountPercent,
    decimal DiscountTotalUsd,
    decimal TaxRatePercent,
    decimal TaxTotalUsd,
    decimal TotalUsd,
    decimal TotalKhr,
    decimal ExchangeRateKhrPerUsd);

public sealed record QrPreviewResponse(
    CheckoutQuote Quote,
    string Payload,
    string QrImageDataUrl,
    string BillNumber,
    CurrencyCode Currency,
    decimal Amount,
    DateTime ExpiresAtUtc);

public sealed record CompletedPaymentInfo(
    PaymentMethod Method,
    CurrencyCode Currency,
    string Provider,
    string Reference,
    string? QrPayload,
    decimal AmountUsd,
    decimal AmountTendered,
    decimal ChangeAmount,
    decimal ChangeAmountUsd);

public sealed record CompletedSaleResponse(
    long SaleId,
    string ReceiptNumber,
    DateTime CreatedAtUtc,
    decimal TotalUsd,
    decimal TotalKhr,
    decimal DiscountTotalUsd,
    decimal TaxTotalUsd,
    CompletedPaymentInfo Payment);

public sealed class CheckoutValidationException : Exception
{
    public CheckoutValidationException(string field, string message, int statusCode = 422)
        : this(new Dictionary<string, string[]> { [field] = [message] }, statusCode)
    {
    }

    public CheckoutValidationException(IReadOnlyDictionary<string, string[]> errors, int statusCode = 422)
        : base(errors.Values.SelectMany(e => e).FirstOrDefault() ?? "Checkout validation failed.")
    {
        Errors = errors;
        StatusCode = statusCode;
    }

    public IReadOnlyDictionary<string, string[]> Errors { get; }
    public int StatusCode { get; }
}
