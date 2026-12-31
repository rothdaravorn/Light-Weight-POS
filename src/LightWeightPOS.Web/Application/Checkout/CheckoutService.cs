using System.Globalization;
using System.Text.RegularExpressions;
using LightWeightPOS.Application.Common;
using LightWeightPOS.Application.Payments;
using LightWeightPOS.Application.Settings;
using LightWeightPOS.Domain.Entities;
using LightWeightPOS.Domain.Enums;
using LightWeightPOS.Infrastructure.Data;
using LightWeightPOS.Infrastructure.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LightWeightPOS.Application.Checkout;

/// <summary>
/// Owns all server-side checkout rules: catalogue prices, stock checks, discounts, tax,
/// cash change, KHQR payloads, card placeholder validation, idempotency and the atomic
/// sale/payment/stock transaction. Browser-submitted totals are never trusted.
/// </summary>
public sealed partial class CheckoutService
{
    private const int MaxLines = 100;
    private const int MaxQuantityPerProduct = 999;
    private const decimal MaxTenderedAmount = 1_000_000_000m;
    private static readonly TimeSpan QrValidity = TimeSpan.FromMinutes(5);

    private readonly ApplicationDbContext _db;
    private readonly StoreSettingsService _settings;
    private readonly TimeProvider _timeProvider;
    private readonly IReceiptNumberGenerator _receiptNumbers;
    private readonly ITransactionCoordinator _transactions;
    private readonly IQrCodeRenderer _qrRenderer;
    private readonly ICardPaymentGateway _cardGateway;
    private readonly StoreOptions _storeOptions;
    private readonly ILogger<CheckoutService> _logger;

    public CheckoutService(
        ApplicationDbContext db,
        StoreSettingsService settings,
        TimeProvider timeProvider,
        IReceiptNumberGenerator receiptNumbers,
        ITransactionCoordinator transactions,
        IQrCodeRenderer qrRenderer,
        ICardPaymentGateway cardGateway,
        IOptions<StoreOptions> storeOptions,
        ILogger<CheckoutService> logger)
    {
        _db = db;
        _settings = settings;
        _timeProvider = timeProvider;
        _receiptNumbers = receiptNumbers;
        _transactions = transactions;
        _qrRenderer = qrRenderer;
        _cardGateway = cardGateway;
        _storeOptions = storeOptions.Value;
        _logger = logger;
    }

    /// <summary>Server-authoritative cart quote. Safe to call repeatedly while the cashier edits the cart.</summary>
    public async Task<CheckoutQuote> QuoteAsync(CheckoutQuoteRequest request, bool canApplyDiscount, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var settings = await _settings.GetAsync(cancellationToken);
        var priced = await BuildPricedCartAsync(request.Items, request.DiscountPercent, canApplyDiscount, trackProducts: false, request.BranchId, settings, cancellationToken);
        return priced.Quote;
    }

    /// <summary>Builds the dynamic KHQR payload and PNG for the current cart without completing the sale.</summary>
    public async Task<QrPreviewResponse> PreviewQrAsync(QrPreviewRequest request, bool canApplyDiscount, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var settings = await _settings.GetAsync(cancellationToken);
        EnsureKhqrConfigured(settings);

        if (!Enum.IsDefined(typeof(CurrencyCode), request.Currency) || request.Currency is not (CurrencyCode.Usd or CurrencyCode.Khr))
        {
            throw new CheckoutValidationException("payment.currency", "Choose USD or KHR for the QR payment.");
        }

        var priced = await BuildPricedCartAsync(request.Items, request.DiscountPercent, canApplyDiscount, trackProducts: false, request.BranchId, settings, cancellationToken);
        var now = _timeProvider.GetUtcNow();
        var expires = now.Add(QrValidity);
        var billNumber = string.IsNullOrWhiteSpace(request.BillNumber)
            ? GenerateBillNumber(settings, now)
            : ValidateBillNumber(request.BillNumber, "billNumber");

        var amount = request.Currency == CurrencyCode.Usd ? priced.Quote.TotalUsd : priced.Quote.TotalKhr;
        var payload = BuildKhqrPayload(settings, amount, request.Currency, billNumber, now, expires);
        var image = _qrRenderer.RenderPngDataUrl(payload);

        return new QrPreviewResponse(priced.Quote, payload, image, billNumber, request.Currency, amount, expires.UtcDateTime);
    }

    /// <summary>
    /// Completes a sale atomically. Idempotent by CheckoutToken so a double-click or network
    /// retry cannot create a duplicate sale.
    /// </summary>
    public async Task<CompletedSaleResponse> CompleteAsync(
        CheckoutCompleteRequest request,
        string cashierId,
        bool canApplyDiscount,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(cashierId))
        {
            throw new CheckoutValidationException("cashier", "Sign in again before completing a sale.", 401);
        }

        if (request.CheckoutToken == Guid.Empty)
        {
            throw new CheckoutValidationException("checkoutToken", "Missing checkout token. Refresh the page and try again.");
        }

        if (request.Payment is null)
        {
            throw new CheckoutValidationException("payment", "Choose a payment method before completing the sale.");
        }

        var existing = await FindExistingSaleAsync(request.CheckoutToken, cashierId, cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        try
        {
            return await _transactions.ExecuteAsync(async () =>
            {
                // Re-check inside the transaction in case the first and second click arrived together.
                var duplicate = await FindExistingSaleAsync(request.CheckoutToken, cashierId, cancellationToken);
                if (duplicate is not null)
                {
                    return duplicate;
                }

                var now = _timeProvider.GetUtcNow();
                var settings = await _settings.GetAsync(cancellationToken);

                var priced = await BuildPricedCartAsync(
                    request.Items,
                    request.DiscountPercent,
                    canApplyDiscount,
                    trackProducts: true,
                    request.BranchId,
                    settings,
                    cancellationToken);

                var payment = await BuildPaymentAsync(request.Payment, priced.Quote, settings, request.CheckoutToken, now, cancellationToken);

                var receiptNumber = await _receiptNumbers.NextAsync(
                    now.UtcDateTime,
                    StoreSettingsDefaults.NormalizePrefix(settings.ReceiptPrefix),
                    cancellationToken,
                    settings.ReceiptNumberFormat);

                var sale = new Sale
                {
                    ReceiptNumber = receiptNumber,
                    CheckoutToken = request.CheckoutToken,
                    CashierId = cashierId,
                    BranchId = request.BranchId is > 0 ? request.BranchId : null,
                    CreatedAtUtc = now.UtcDateTime,
                    Status = SaleStatus.Completed,
                    SubtotalKhr = priced.Quote.SubtotalKhr,
                    SubtotalUsd = priced.Quote.SubtotalUsd,
                    DiscountPercent = priced.Quote.DiscountPercent,
                    DiscountTotalKhr = priced.Quote.DiscountTotalKhr,
                    DiscountTotalUsd = priced.Quote.DiscountTotalUsd,
                    TaxRatePercent = priced.Quote.TaxRatePercent,
                    TaxTotalKhr = priced.Quote.TaxTotalKhr,
                    TaxTotalUsd = priced.Quote.TaxTotalUsd,
                    TotalKhr = priced.Quote.TotalKhr,
                    TotalUsd = priced.Quote.TotalUsd,
                    ExchangeRateKhrPerUsd = priced.Quote.ExchangeRateKhrPerUsd,
                    Payment = payment
                };

                foreach (var line in priced.Lines)
                {
                    sale.Items.Add(new SaleItem
                    {
                        ProductId = line.Product.Id,
                        ProductName = line.Product.Name,
                        Sku = line.Product.Sku,
                        Barcode = line.Product.Barcode,
                        Quantity = line.Quantity,
                        UnitPriceKhr = line.UnitPriceKhr,
                        LineTotalKhr = line.LineTotalKhr,
                        IsTaxable = line.Product.IsTaxable
                    });
                }

                _db.Sales.Add(sale);

                foreach (var line in priced.Lines)
                {
                    var stockBefore = line.Product.StockQuantity;
                    var stockAfter = stockBefore - line.Quantity;

                    // Defensive: BuildPricedCartAsync already rejected insufficient stock.
                    if (stockAfter < 0)
                    {
                        throw new CheckoutValidationException("items", $"\"{line.Product.Name}\" no longer has enough stock. Review the cart and try again.", 409);
                    }

                    line.Product.StockQuantity = stockAfter;
                    line.Product.UpdatedAtUtc = now.UtcDateTime;

                    _db.StockAdjustments.Add(new StockAdjustment
                    {
                        Product = line.Product,
                        QuantityChange = -line.Quantity,
                        StockBefore = stockBefore,
                        StockAfter = stockAfter,
                        Reason = $"Sale {receiptNumber}",
                        AdjustedByUserId = cashierId,
                        CreatedAtUtc = now.UtcDateTime
                    });
                }

                await _db.SaveChangesAsync(cancellationToken);

                _logger.LogInformation(
                    "Sale {ReceiptNumber} completed by {CashierId}: {Method}, {TotalKhr} KHR ({TotalUsd} USD), {ItemLines} lines.",
                    sale.ReceiptNumber,
                    cashierId,
                    sale.Payment!.Method,
                    sale.TotalKhr,
                    sale.TotalUsd,
                    sale.Items.Count);

                return MapCompleted(sale);
            }, cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            _logger.LogWarning(ex, "Concurrency conflict while completing checkout token {CheckoutToken}.", request.CheckoutToken);
            _db.ChangeTracker.Clear();
            throw new CheckoutValidationException("cart", "Stock changed while completing this sale. Review the cart and try again.", 409);
        }
        catch (DbUpdateException ex)
        {
            _logger.LogWarning(ex, "Database update failed while completing checkout token {CheckoutToken}.", request.CheckoutToken);
            _db.ChangeTracker.Clear();

            // A concurrent retry may have won the unique CheckoutToken race; return that sale instead.
            var winner = await FindExistingSaleAsync(request.CheckoutToken, cashierId, cancellationToken);
            if (winner is not null)
            {
                return winner;
            }

            throw new CheckoutValidationException("cart", "The sale could not be saved. Please review the cart and try again.", 409);
        }
    }

    private async Task<PricedCart> BuildPricedCartAsync(
        IReadOnlyList<CartItemRequest>? items,
        decimal discountPercent,
        bool canApplyDiscount,
        bool trackProducts,
        long? branchId,
        StoreSettings settings,
        CancellationToken cancellationToken)
    {
        if (items is null || items.Count == 0)
        {
            throw ItemsError("Add at least one product before continuing.");
        }

        if (items.Count > MaxLines)
        {
            throw ItemsError($"A sale cannot contain more than {MaxLines} lines.");
        }

        // Merge duplicate product ids and reject nonsense quantities even if called outside the API pipeline.
        var merged = new List<(int ProductId, int Quantity)>();
        var positions = new Dictionary<int, int>();
        foreach (var item in items)
        {
            if (item.ProductId <= 0)
            {
                throw ItemsError("One of the products is invalid. Remove it and try again.");
            }

            if (item.Quantity is < 1 or > MaxQuantityPerProduct)
            {
                throw ItemsError($"Quantity must be between 1 and {MaxQuantityPerProduct} for each product.");
            }

            if (positions.TryGetValue(item.ProductId, out var position))
            {
                var combined = merged[position].Quantity + item.Quantity;
                if (combined > MaxQuantityPerProduct)
                {
                    throw ItemsError($"Quantity for a product cannot exceed {MaxQuantityPerProduct}.");
                }

                merged[position] = (item.ProductId, combined);
            }
            else
            {
                positions[item.ProductId] = merged.Count;
                merged.Add((item.ProductId, item.Quantity));
            }
        }

        if (merged.Count > MaxLines)
        {
            throw ItemsError($"A sale cannot contain more than {MaxLines} different products.");
        }

        if (discountPercent is < 0m or > 100m)
        {
            throw new CheckoutValidationException("discountPercent", "Discount must be between 0 and 100 percent.");
        }

        var discount = Money.RoundPercent(discountPercent);
        if (discount > 0m && !canApplyDiscount)
        {
            throw new CheckoutValidationException("discountPercent", "Only managers and administrators can apply an order discount.");
        }

        if (discount > settings.MaxManualDiscountPercent)
        {
            throw new CheckoutValidationException(
                "discountPercent",
                $"Discount cannot exceed {settings.MaxManualDiscountPercent.ToString("0.##", CultureInfo.InvariantCulture)}%.");
        }

        var branchFilter = branchId is > 0 ? branchId.Value : (long?)null;
        if (branchFilter is not null)
        {
            var branchExists = await _db.Branches.AnyAsync(
                b => b.Id == branchFilter.Value && b.IsActive,
                cancellationToken);
            if (!branchExists)
            {
                throw new CheckoutValidationException("branchId", "Choose an active branch for this sale.");
            }
        }

        var ids = merged.Select(m => m.ProductId).ToList();
        IQueryable<Product> query = _db.Products;
        if (!trackProducts)
        {
            query = query.AsNoTracking();
        }

        if (branchFilter is not null)
        {
            var branchIdValue = branchFilter.Value;
            // Shared products (no branch) can be sold at every branch.
            query = query.Where(p => p.BranchId == null || p.BranchId == branchIdValue);
        }

        var products = await query.Where(p => ids.Contains(p.Id)).ToListAsync(cancellationToken);
        var byId = products.ToDictionary(p => p.Id);

        var stockErrors = new List<string>();
        for (var i = 0; i < merged.Count; i++)
        {
            var (productId, quantity) = merged[i];
            if (!byId.TryGetValue(productId, out var product))
            {
                stockErrors.Add("One or more products in the cart are no longer available.");
                continue;
            }

            if (!product.IsActive)
            {
                stockErrors.Add($"\"{product.Name}\" is no longer available for sale.");
            }
            else if (product.StockQuantity <= 0)
            {
                stockErrors.Add($"\"{product.Name}\" is out of stock.");
            }
            else if (quantity > product.StockQuantity)
            {
                stockErrors.Add(product.StockQuantity == 1
                    ? $"Only 1 × \"{product.Name}\" is in stock."
                    : $"Only {product.StockQuantity} × \"{product.Name}\" are in stock.");
            }
        }

        if (stockErrors.Count > 0)
        {
            throw new CheckoutValidationException(new Dictionary<string, string[]> { ["items"] = stockErrors.Distinct().ToArray() }, 422);
        }

        var pricingInputs = merged.Select(m =>
        {
            var product = byId[m.ProductId];
            return new PricingLineInput(product.Id, product.Name, product.Sku, product.IsTaxable, product.UnitPrice, m.Quantity);
        }).ToList();

        var pricing = PricingEngine.Calculate(pricingInputs, discount, settings.TaxRatePercent);
        var exchangeRate = settings.ExchangeRateKhrPerUsd;
        var subtotalUsd = Money.ToUsd(pricing.SubtotalKhr, exchangeRate);
        var discountTotalUsd = Money.ToUsd(pricing.DiscountTotalKhr, exchangeRate);
        var taxTotalUsd = Money.ToUsd(pricing.TaxTotalKhr, exchangeRate);
        var totalUsd = Money.ToUsd(pricing.TotalKhr, exchangeRate);

        var quoteLines = new List<CheckoutQuoteItem>(merged.Count);
        var cartLines = new List<CartLine>(merged.Count);
        for (var i = 0; i < merged.Count; i++)
        {
            var product = byId[merged[i].ProductId];
            var pricedLine = pricing.Lines[i];
            var unitPriceUsd = Money.ToUsd(pricedLine.UnitPriceKhr, exchangeRate);
            var lineTotalUsd = Money.ToUsd(pricedLine.LineTotalKhr, exchangeRate);
            quoteLines.Add(new CheckoutQuoteItem(
                product.Id,
                product.Name,
                product.Sku,
                product.IsTaxable,
                pricedLine.UnitPriceKhr,
                unitPriceUsd,
                pricedLine.Quantity,
                product.StockQuantity,
                pricedLine.LineTotalKhr,
                lineTotalUsd));
            cartLines.Add(new CartLine(product, pricedLine.Quantity, pricedLine.UnitPriceKhr, pricedLine.LineTotalKhr));
        }

        var quote = new CheckoutQuote(
            quoteLines,
            pricing.SubtotalKhr,
            subtotalUsd,
            pricing.DiscountPercent,
            pricing.DiscountTotalKhr,
            discountTotalUsd,
            pricing.TaxRatePercent,
            pricing.TaxTotalKhr,
            taxTotalUsd,
            pricing.TotalKhr,
            totalUsd,
            exchangeRate);

        return new PricedCart(quote, cartLines);
    }

    private async Task<Payment> BuildPaymentAsync(
        PaymentRequest request,
        CheckoutQuote quote,
        StoreSettings settings,
        Guid checkoutToken,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(typeof(PaymentMethod), request.Method))
        {
            throw new CheckoutValidationException("payment.method", "Choose a supported payment method.");
        }

        var payment = new Payment
        {
            Method = request.Method,
            Status = PaymentStatus.Captured,
            Currency = request.Currency,
            AmountKhr = quote.TotalKhr,
            AmountUsd = quote.TotalUsd,
            ExchangeRateKhrPerUsd = quote.ExchangeRateKhrPerUsd,
            PaidAtUtc = now.UtcDateTime
        };

        switch (request.Method)
        {
            case PaymentMethod.Cash:
                BuildCashPayment(request, quote, payment);
                break;

            case PaymentMethod.Khqr:
                BuildKhqrPayment(request, quote, settings, payment, now);
                break;

            case PaymentMethod.Card:
                await BuildCardPaymentAsync(request, quote, checkoutToken, payment, cancellationToken);
                break;

            default:
                throw new CheckoutValidationException("payment.method", "Choose a supported payment method.");
        }

        return payment;
    }

    private static void BuildCashPayment(PaymentRequest request, CheckoutQuote quote, Payment payment)
    {
        if (request.Currency is not (CurrencyCode.Usd or CurrencyCode.Khr))
        {
            throw new CheckoutValidationException("payment.currency", "Cash can be accepted in USD or KHR only.");
        }

        if (request.TenderedAmount is null)
        {
            throw new CheckoutValidationException("payment.tenderedAmount", "Enter the cash amount received from the customer.");
        }

        var rawTendered = request.TenderedAmount.Value;
        if (rawTendered < 0m || rawTendered > MaxTenderedAmount)
        {
            throw new CheckoutValidationException("payment.tenderedAmount", "Enter a valid cash amount.");
        }

        decimal tendered;
        decimal due;
        decimal change;

        if (request.Currency == CurrencyCode.Usd)
        {
            tendered = Money.RoundUsd(rawTendered);
            due = quote.TotalUsd;
            change = Money.RoundUsd(tendered - due);

            if (change < 0m)
            {
                throw new CheckoutValidationException(
                    "payment.tenderedAmount",
                    $"Cash received is less than the {due.ToString("0.00", CultureInfo.InvariantCulture)} USD due.");
            }

            payment.ChangeAmountUsd = change;
            payment.ChangeAmountKhr = Money.ToKhr(change, quote.ExchangeRateKhrPerUsd);
        }
        else
        {
            if (rawTendered != decimal.Truncate(rawTendered))
            {
                throw new CheckoutValidationException("payment.tenderedAmount", "KHR cash amounts must be in whole riel.");
            }

            tendered = rawTendered;
            due = quote.TotalKhr;
            change = tendered - due;

            if (change < 0m)
            {
                throw new CheckoutValidationException(
                    "payment.tenderedAmount",
                    $"Cash received is less than the {due.ToString("N0", CultureInfo.InvariantCulture)} KHR due.");
            }

            payment.ChangeAmountKhr = change;
            payment.ChangeAmountUsd = Money.ToUsd(change, quote.ExchangeRateKhrPerUsd);
        }

        payment.Currency = request.Currency;
        payment.Provider = "cash";
        payment.AmountTendered = tendered;
        payment.ChangeAmount = change;
    }

    private void BuildKhqrPayment(PaymentRequest request, CheckoutQuote quote, StoreSettings settings, Payment payment, DateTimeOffset now)
    {
        EnsureKhqrConfigured(settings);

        if (request.Currency is not (CurrencyCode.Usd or CurrencyCode.Khr))
        {
            throw new CheckoutValidationException("payment.currency", "KHQR payments can be made in USD or KHR only.");
        }

        var billNumber = string.IsNullOrWhiteSpace(request.QrBillNumber)
            ? GenerateBillNumber(settings, now)
            : ValidateBillNumber(request.QrBillNumber, "payment.qrBillNumber");

        var amount = request.Currency == CurrencyCode.Usd ? quote.TotalUsd : quote.TotalKhr;
        var payload = BuildKhqrPayload(settings, amount, request.Currency, billNumber, now, now.Add(QrValidity));

        payment.Currency = request.Currency;
        payment.Provider = "KHQR dynamic (manual confirmation)";
        payment.AmountTendered = amount;
        payment.ChangeAmount = 0m;
        payment.ChangeAmountKhr = 0m;
        payment.ChangeAmountUsd = 0m;
        payment.ExternalReference = billNumber;
        payment.QrPayload = payload;
    }

    private async Task BuildCardPaymentAsync(PaymentRequest request, CheckoutQuote quote, Guid checkoutToken, Payment payment, CancellationToken cancellationToken)
    {
        if (request.Currency != CurrencyCode.Usd)
        {
            throw new CheckoutValidationException("payment.currency", "Card payments are recorded in USD.");
        }

        payment.Currency = CurrencyCode.Usd;
        payment.AmountTendered = quote.TotalUsd;
        payment.ChangeAmount = 0m;
        payment.ChangeAmountKhr = 0m;
        payment.ChangeAmountUsd = 0m;

        if (_cardGateway.IsConfigured)
        {
            var authorization = await _cardGateway.AuthorizeAsync(
                new CardAuthorizationRequest(quote.TotalUsd, checkoutToken, request.CardReference),
                cancellationToken);

            if (!authorization.Approved)
            {
                throw new CheckoutValidationException("payment.cardReference", authorization.DeclineMessage ?? "The card payment was declined.");
            }

            payment.Provider = string.IsNullOrWhiteSpace(authorization.Provider) ? _cardGateway.ProviderName : authorization.Provider;
            payment.ExternalReference = authorization.Reference;
            return;
        }

        // Placeholder workflow: no card provider is connected. The cashier charges a standalone
        // terminal and records its approval/reference code here so the sale can be completed.
        var reference = (request.CardReference ?? string.Empty).Trim();
        if (reference.Length is < 2 or > 64)
        {
            throw new CheckoutValidationException("payment.cardReference", "Enter the approval or reference code from the card terminal.");
        }

        payment.Provider = _cardGateway.ProviderName;
        payment.ExternalReference = reference;
    }

    private static void EnsureKhqrConfigured(StoreSettings settings)
    {
        if (!settings.KhqrEnabled)
        {
            throw new CheckoutValidationException("payment.method", "KHQR payments are disabled. Ask an administrator to enable them in Settings.");
        }

        if (string.IsNullOrWhiteSpace(settings.KhqrBakongAccountId))
        {
            throw new CheckoutValidationException("payment.method", "KHQR is not configured. Ask an administrator to add a Bakong account in Settings.");
        }
    }

    private string BuildKhqrPayload(StoreSettings settings, decimal amount, CurrencyCode currency, string billNumber, DateTimeOffset now, DateTimeOffset expires)
        => KhqrPayloadBuilder.BuildDynamic(new KhqrPayloadRequest(
            settings.KhqrBakongAccountId,
            settings.KhqrMerchantName,
            settings.KhqrMerchantCity,
            settings.KhqrMerchantCategoryCode,
            billNumber,
            settings.KhqrMobileNumber,
            settings.KhqrStoreLabel,
            settings.KhqrTerminalLabel,
            currency,
            amount,
            now,
            expires));

    private string GenerateBillNumber(StoreSettings settings, DateTimeOffset now)
    {
        var timeZone = TimeZoneHelper.Resolve(_storeOptions.TimeZoneId);
        var local = TimeZoneHelper.ToLocal(now.UtcDateTime, timeZone);
        var prefix = StoreSettingsDefaults.NormalizePrefix(settings.ReceiptPrefix);
        return $"{prefix}{local:yyMMddHHmmss}{Random.Shared.Next(100, 1000)}";
    }

    private static string ValidateBillNumber(string raw, string field)
    {
        var trimmed = raw.Trim();
        if (!BillNumberRegex().IsMatch(trimmed))
        {
            throw new CheckoutValidationException(field, "QR bill number must be 4–25 letters, digits or hyphens.");
        }

        return trimmed;
    }

    private async Task<CompletedSaleResponse?> FindExistingSaleAsync(Guid checkoutToken, string cashierId, CancellationToken cancellationToken)
    {
        var sale = await _db.Sales.AsNoTracking()
            .Include(s => s.Payment)
            .FirstOrDefaultAsync(s => s.CheckoutToken == checkoutToken, cancellationToken);

        if (sale is null)
        {
            return null;
        }

        if (!string.Equals(sale.CashierId, cashierId, StringComparison.Ordinal))
        {
            throw new CheckoutValidationException("checkoutToken", "This checkout token is already in use. Refresh the page and try again.", 409);
        }

        return MapCompleted(sale);
    }

    private static CompletedSaleResponse MapCompleted(Sale sale)
    {
        var payment = sale.Payment ?? throw new InvalidOperationException("A completed sale must have a payment.");

        return new CompletedSaleResponse(
            sale.Id,
            sale.ReceiptNumber,
            sale.CreatedAtUtc,
            sale.SubtotalKhr,
            sale.SubtotalUsd,
            sale.DiscountTotalKhr,
            sale.DiscountTotalUsd,
            sale.TaxTotalKhr,
            sale.TaxTotalUsd,
            sale.TotalKhr,
            sale.TotalUsd,
            new CompletedPaymentInfo(
                payment.Method,
                payment.Currency,
                payment.Provider,
                payment.ExternalReference ?? string.Empty,
                payment.QrPayload,
                payment.AmountKhr,
                payment.AmountUsd,
                payment.AmountTendered,
                payment.ChangeAmount,
                payment.ChangeAmountKhr,
                payment.ChangeAmountUsd));
    }

    private static CheckoutValidationException ItemsError(params string[] messages)
        => new(new Dictionary<string, string[]> { ["items"] = messages }, 422);

    [GeneratedRegex("^[A-Za-z0-9-]{4,25}$")]
    private static partial Regex BillNumberRegex();

    private sealed record PricedCart(CheckoutQuote Quote, IReadOnlyList<CartLine> Lines);

    private sealed record CartLine(Product Product, int Quantity, decimal UnitPriceKhr, decimal LineTotalKhr);
}
