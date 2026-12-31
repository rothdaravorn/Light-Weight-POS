using System.Globalization;
using LightWeightPOS.Application.Checkout;
using LightWeightPOS.Application.Settings;
using LightWeightPOS.Domain.Entities;
using LightWeightPOS.Domain.Enums;
using LightWeightPOS.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace LightWeightPOS.Tests;

public sealed class CheckoutServiceTests
{
    private sealed class Fixture : IDisposable
    {
        public const string CashierId = "cashier-1";
        public const string OtherCashierId = "cashier-2";

        public ApplicationDbContext Db { get; }
        public StoreSettings Settings { get; }
        public FixedTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 12, 25, 8, 30, 15, TimeSpan.Zero));
        public FixedReceiptNumberGenerator Receipts { get; } = new("20261225");
        public NoOpTransactionCoordinator Transactions { get; } = new();
        public FakeQrCodeRenderer Qr { get; } = new();
        public FakeCardPaymentGateway Card { get; } = new() { IsConfigured = false, ProviderName = "Standalone card terminal (manual entry)" };

        public Product Rice { get; }
        public Product Eggs { get; }
        public Product Inactive { get; }
        public Product SoldOut { get; }
        public Product Sparse { get; }

        public Fixture()
        {
            Db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase($"checkout-{Guid.NewGuid()}")
                .Options);

            Settings = new StoreSettings
            {
                StoreName = "Borey Mart",
                ReceiptPrefix = "BM",
                TaxRatePercent = 10m,
                ExchangeRateKhrPerUsd = 4100m,
                MaxManualDiscountPercent = 30m,
                KhqrEnabled = true,
                KhqrBakongAccountId = "boreymart@acleda",
                KhqrMerchantName = "Borey Mart",
                KhqrMerchantCity = "Phnom Penh",
                KhqrMobileNumber = "855235550188",
                KhqrStoreLabel = "Borey Mart",
                KhqrTerminalLabel = "COUNTER 1",
                KhqrMerchantCategoryCode = "5999",
                UpdatedAtUtc = Clock.GetUtcNow().UtcDateTime
            };
            var category = new Category { Name = "Pantry", CreatedAtUtc = Clock.GetUtcNow().UtcDateTime };
            var cashier = new ApplicationUser
            {
                Id = CashierId,
                UserName = "cashier@boreymart.local",
                NormalizedUserName = "CASHIER@BOREYMART.LOCAL",
                Email = "cashier@boreymart.local",
                NormalizedEmail = "CASHIER@BOREYMART.LOCAL",
                FullName = "Sophea Chan",
                IsActive = true,
                CreatedAtUtc = Clock.GetUtcNow().UtcDateTime
            };
            var other = new ApplicationUser
            {
                Id = OtherCashierId,
                UserName = "cashier2@boreymart.local",
                NormalizedUserName = "CASHIER2@BOREYMART.LOCAL",
                Email = "cashier2@boreymart.local",
                NormalizedEmail = "CASHIER2@BOREYMART.LOCAL",
                FullName = "Vichea Lim",
                IsActive = true,
                CreatedAtUtc = Clock.GetUtcNow().UtcDateTime
            };

            Rice = NewProduct("Thai Jasmine Rice 5kg", "RICE-5", "8850001000017", category, 14350m, taxable: true, stock: 5, reorder: 2);
            Eggs = NewProduct("Farm Eggs 10 pcs", "FRS-EGG-010", "8850001000257", category, 9840m, taxable: false, stock: 10, reorder: 3);
            Inactive = NewProduct("Discontinued Noodles", "OLD-001", "8850001000999", category, 4100m, taxable: true, stock: 10, reorder: 2, active: false);
            SoldOut = NewProduct("Sold Out Soda", "SODA-0", "8850001000888", category, 5125m, taxable: true, stock: 0, reorder: 2);
            Sparse = NewProduct("Single Banana", "BAN-1", "8850001000777", category, 2050m, taxable: false, stock: 1, reorder: 1);

            Db.AddRange(Settings, cashier, other, Rice, Eggs, Inactive, SoldOut, Sparse);
            Db.SaveChanges();
        }

        private Product NewProduct(string name, string sku, string barcode, Category category, decimal price, bool taxable, int stock, int reorder, bool active = true)
            => new()
            {
                Name = name,
                Sku = sku,
                Barcode = barcode,
                Category = category,
                UnitPrice = price,
                CostPrice = Math.Round(price * 0.7m, 0, MidpointRounding.AwayFromZero),
                IsTaxable = taxable,
                StockQuantity = stock,
                ReorderThreshold = reorder,
                IsActive = active,
                CreatedAtUtc = Clock.GetUtcNow().UtcDateTime
            };

        public CheckoutService CreateService()
        {
            var settingsService = new StoreSettingsService(Db, Clock, NullLogger<StoreSettingsService>.Instance);
            return new CheckoutService(
                Db,
                settingsService,
                Clock,
                Receipts,
                Transactions,
                Qr,
                Card,
                TestOptions.Store("UTC"),
                NullLogger<CheckoutService>.Instance);
        }

        public void Dispose() => Db.Dispose();
    }

    private static CheckoutQuoteRequest QuoteRequest(decimal discount, params (int ProductId, int Quantity)[] items)
        => new()
        {
            DiscountPercent = discount,
            Items = items.Select(i => new CartItemRequest { ProductId = i.ProductId, Quantity = i.Quantity }).ToList()
        };

    private static CheckoutCompleteRequest CompleteRequest(
        Guid token,
        PaymentRequest payment,
        decimal discount = 0m,
        params (int ProductId, int Quantity)[] items)
        => new()
        {
            CheckoutToken = token,
            DiscountPercent = discount,
            Items = items.Select(i => new CartItemRequest { ProductId = i.ProductId, Quantity = i.Quantity }).ToList(),
            Payment = payment
        };

    private static PaymentRequest Cash(decimal tendered, CurrencyCode currency = CurrencyCode.Usd)
        => new() { Method = PaymentMethod.Cash, Currency = currency, TenderedAmount = tendered };

    private static async Task<CheckoutValidationException> ExpectError(Func<Task> action, string key, int? status = null)
    {
        var ex = await Assert.ThrowsAsync<CheckoutValidationException>(action);
        Assert.True(ex.Errors.ContainsKey(key), $"Expected error key '{key}', got: {string.Join(", ", ex.Errors.Keys)}");
        Assert.NotEmpty(ex.Errors[key]);
        if (status is not null)
        {
            Assert.Equal(status.Value, ex.StatusCode);
        }

        return ex;
    }

    /* ---------------------------------------------------------------------
       Quote
       --------------------------------------------------------------------- */

    [Fact]
    public async Task Quote_RepricesFromDatabase_ForTaxableAndExemptItems()
    {
        using var fx = new Fixture();
        var service = fx.CreateService();

        var quote = await service.QuoteAsync(
            QuoteRequest(0m, (fx.Rice.Id, 2), (fx.Eggs.Id, 1)),
            canApplyDiscount: true);

        Assert.Equal(38540m, quote.SubtotalKhr);
        Assert.Equal(9.40m, quote.SubtotalUsd);
        Assert.Equal(0m, quote.DiscountTotalKhr);
        Assert.Equal(0m, quote.DiscountTotalUsd);
        Assert.Equal(0m, quote.DiscountPercent);
        Assert.Equal(10m, quote.TaxRatePercent);
        Assert.Equal(2870m, quote.TaxTotalKhr);
        Assert.Equal(0.70m, quote.TaxTotalUsd);
        Assert.Equal(41410m, quote.TotalKhr);
        Assert.Equal(10.10m, quote.TotalUsd);
        Assert.Equal(4100m, quote.ExchangeRateKhrPerUsd);

        Assert.Collection(quote.Items,
            line =>
            {
                Assert.Equal(fx.Rice.Id, line.ProductId);
                Assert.Equal("Thai Jasmine Rice 5kg", line.Name);
                Assert.Equal("RICE-5", line.Sku);
                Assert.True(line.IsTaxable);
                Assert.Equal(14350m, line.UnitPriceKhr);
                Assert.Equal(3.50m, line.UnitPriceUsd);
                Assert.Equal(2, line.Quantity);
                Assert.Equal(5, line.StockQuantity);
                Assert.Equal(28700m, line.LineTotalKhr);
                Assert.Equal(7.00m, line.LineTotalUsd);
            },
            line =>
            {
                Assert.Equal(fx.Eggs.Id, line.ProductId);
                Assert.False(line.IsTaxable);
                Assert.Equal(9840m, line.UnitPriceKhr);
                Assert.Equal(9840m, line.LineTotalKhr);
                Assert.Equal(2.40m, line.LineTotalUsd);
                Assert.Equal(10, line.StockQuantity);
            });
    }

    [Fact]
    public async Task Quote_WithDiscount_AppliesDiscountBeforeTaxOnTaxablePortion()
    {
        using var fx = new Fixture();
        var service = fx.CreateService();

        var quote = await service.QuoteAsync(
            QuoteRequest(10m, (fx.Rice.Id, 2), (fx.Eggs.Id, 1)),
            canApplyDiscount: true);

        Assert.Equal(38540m, quote.SubtotalKhr);
        Assert.Equal(3854m, quote.DiscountTotalKhr);
        Assert.Equal(2583m, quote.TaxTotalKhr);
        Assert.Equal(37269m, quote.TotalKhr);
        Assert.Equal(9.40m, quote.SubtotalUsd);
        Assert.Equal(0.94m, quote.DiscountTotalUsd);
        Assert.Equal(0.63m, quote.TaxTotalUsd);
        Assert.Equal(9.09m, quote.TotalUsd);
    }

    [Fact]
    public async Task Quote_MergesDuplicateCartLines()
    {
        using var fx = new Fixture();
        var service = fx.CreateService();

        var quote = await service.QuoteAsync(
            QuoteRequest(0m, (fx.Rice.Id, 2), (fx.Rice.Id, 1)),
            canApplyDiscount: true);

        var line = Assert.Single(quote.Items);
        Assert.Equal(3, line.Quantity);
        Assert.Equal(43050m, quote.SubtotalKhr);
        Assert.Equal(4305m, quote.TaxTotalKhr);
        Assert.Equal(47355m, quote.TotalKhr);
        Assert.Equal(10.50m, quote.SubtotalUsd);
        Assert.Equal(1.05m, quote.TaxTotalUsd);
        Assert.Equal(11.55m, quote.TotalUsd);
    }

    [Fact]
    public async Task Quote_DiscountAboveMaxOrWithoutPermission_IsRejected()
    {
        using var fx = new Fixture();
        var service = fx.CreateService();

        await ExpectError(() => service.QuoteAsync(QuoteRequest(10m, (fx.Rice.Id, 1)), canApplyDiscount: false),
            "discountPercent", 422);
        await ExpectError(() => service.QuoteAsync(QuoteRequest(30.01m, (fx.Rice.Id, 1)), canApplyDiscount: true),
            "discountPercent", 422);

        // Exactly the configured maximum is allowed for a manager.
        var atLimit = await service.QuoteAsync(QuoteRequest(30m, (fx.Rice.Id, 1)), canApplyDiscount: true);
        Assert.Equal(30m, atLimit.DiscountPercent);
        Assert.Equal(4305m, atLimit.DiscountTotalKhr);
        Assert.Equal(1.05m, atLimit.DiscountTotalUsd);
    }

    [Fact]
    public async Task Quote_InsufficientStock_IsRejectedWithAllMessages()
    {
        using var fx = new Fixture();
        var service = fx.CreateService();

        var ex = await ExpectError(
            () => service.QuoteAsync(QuoteRequest(0m, (fx.Rice.Id, 6), (fx.Sparse.Id, 2)), canApplyDiscount: true),
            "items", 422);

        Assert.Equal(2, ex.Errors["items"].Length);
        Assert.Contains(ex.Errors["items"], m => m.Contains("Thai Jasmine Rice", StringComparison.Ordinal));
        Assert.Contains(ex.Errors["items"], m => m.Contains("Single Banana", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Quote_InactiveUnknownOutOfStockAndBadInput_AreRejected()
    {
        using var fx = new Fixture();
        var service = fx.CreateService();

        await ExpectError(() => service.QuoteAsync(QuoteRequest(0m, (fx.Inactive.Id, 1)), true), "items", 422);
        await ExpectError(() => service.QuoteAsync(QuoteRequest(0m, (fx.SoldOut.Id, 1)), true), "items", 422);
        await ExpectError(() => service.QuoteAsync(QuoteRequest(0m, (99999, 1)), true), "items", 422);
        await ExpectError(() => service.QuoteAsync(QuoteRequest(0m, (fx.Rice.Id, 0)), true), "items", 422);
        await ExpectError(() => service.QuoteAsync(QuoteRequest(0m, (fx.Rice.Id, 1000)), true), "items", 422);
        await ExpectError(() => service.QuoteAsync(QuoteRequest(0m, (0, 1)), true), "items", 422);
        await ExpectError(() => service.QuoteAsync(QuoteRequest(0m), true), "items", 422);
        await ExpectError(() => service.QuoteAsync(QuoteRequest(-1m, (fx.Rice.Id, 1)), true), "discountPercent", 422);
        await ExpectError(() => service.QuoteAsync(QuoteRequest(101m, (fx.Rice.Id, 1)), true), "discountPercent", 422);
    }

    [Fact]
    public async Task Quote_NeverMutatesStockOrCreatesSales()
    {
        using var fx = new Fixture();
        var service = fx.CreateService();

        await service.QuoteAsync(QuoteRequest(0m, (fx.Rice.Id, 5)), true);

        fx.Db.ChangeTracker.Clear();
        Assert.Equal(5, (await fx.Db.Products.SingleAsync(p => p.Id == fx.Rice.Id)).StockQuantity);
        Assert.Empty(await fx.Db.Sales.ToListAsync());
    }

    /* ---------------------------------------------------------------------
       KHQR preview
       --------------------------------------------------------------------- */

    [Fact]
    public async Task PreviewQr_ReturnsDynamicUsdPayloadAndFiveMinuteExpiry()
    {
        using var fx = new Fixture();
        var service = fx.CreateService();

        var preview = await service.PreviewQrAsync(new QrPreviewRequest
        {
            Currency = CurrencyCode.Usd,
            DiscountPercent = 0m,
            Items = [new CartItemRequest { ProductId = fx.Rice.Id, Quantity = 2 }]
        }, canApplyDiscount: true);

        Assert.Equal(CurrencyCode.Usd, preview.Currency);
        Assert.Equal(7.70m, preview.Amount);
        Assert.Equal(preview.Quote.TotalUsd, preview.Amount);
        Assert.Equal("data:image/png;base64,TESTQR", preview.QrImageDataUrl);
        Assert.Equal(preview.Payload, fx.Qr.LastPayload);
        Assert.Equal(fx.Clock.GetUtcNow().UtcDateTime.AddMinutes(5), preview.ExpiresAtUtc);
        Assert.Matches("^BM\\d{12}\\d{3}$", preview.BillNumber);
        Assert.StartsWith("000201010212", preview.Payload);
        Assert.Contains("5303840", preview.Payload);
        Assert.Contains("54047.70", preview.Payload);
        Assert.Contains("5802KH", preview.Payload);
        Assert.Contains("01" + preview.BillNumber.Length.ToString("00", CultureInfo.InvariantCulture) + preview.BillNumber, preview.Payload);
        Assert.Empty(await fx.Db.Sales.ToListAsync());
    }

    [Fact]
    public async Task PreviewQr_Khr_UsesWholeRielAmountAndCurrency116()
    {
        using var fx = new Fixture();
        var service = fx.CreateService();

        var preview = await service.PreviewQrAsync(new QrPreviewRequest
        {
            Currency = CurrencyCode.Khr,
            BillNumber = "  BM-QR-77  ",
            Items = [new CartItemRequest { ProductId = fx.Rice.Id, Quantity = 2 }]
        }, canApplyDiscount: true);

        Assert.Equal(CurrencyCode.Khr, preview.Currency);
        Assert.Equal(31570m, preview.Amount);
        Assert.Equal("BM-QR-77", preview.BillNumber);
        Assert.Contains("5303116", preview.Payload);
        Assert.Contains("540531570", preview.Payload);
    }

    [Fact]
    public async Task PreviewQr_InvalidBillCurrencyOrDisabledConfig_IsRejected()
    {
        using var fx = new Fixture();
        var service = fx.CreateService();

        await ExpectError(() => service.PreviewQrAsync(new QrPreviewRequest
        {
            Currency = CurrencyCode.Usd,
            BillNumber = "bad bill!",
            Items = [new CartItemRequest { ProductId = fx.Rice.Id, Quantity = 1 }]
        }, true), "billNumber", 422);

        await ExpectError(() => service.PreviewQrAsync(new QrPreviewRequest
        {
            Currency = (CurrencyCode)99,
            Items = [new CartItemRequest { ProductId = fx.Rice.Id, Quantity = 1 }]
        }, true), "payment.currency", 422);

        fx.Settings.KhqrEnabled = false;
        await ExpectError(() => service.PreviewQrAsync(new QrPreviewRequest
        {
            Currency = CurrencyCode.Usd,
            Items = [new CartItemRequest { ProductId = fx.Rice.Id, Quantity = 1 }]
        }, true), "payment.method", 422);
        Assert.Null(fx.Qr.LastPayload);
    }

    /* ---------------------------------------------------------------------
       Complete: cash
       --------------------------------------------------------------------- */

    [Fact]
    public async Task Complete_CashUsd_SavesSalePaymentStockMovementAndReturnsChange()
    {
        using var fx = new Fixture();
        var service = fx.CreateService();
        var token = Guid.NewGuid();
        var request = CompleteRequest(token, Cash(10.00m), 0m, (fx.Rice.Id, 2));

        var result = await service.CompleteAsync(request, Fixture.CashierId, canApplyDiscount: false);

        Assert.True(result.SaleId > 0);
        Assert.Equal("BM-20261225-000001", result.ReceiptNumber);
        Assert.Equal(fx.Clock.GetUtcNow().UtcDateTime, result.CreatedAtUtc);
        Assert.Equal(31570m, result.TotalKhr);
        Assert.Equal(7.70m, result.TotalUsd);
        Assert.Equal(0m, result.DiscountTotalKhr);
        Assert.Equal(0m, result.DiscountTotalUsd);
        Assert.Equal(2870m, result.TaxTotalKhr);
        Assert.Equal(0.70m, result.TaxTotalUsd);
        Assert.Equal(PaymentMethod.Cash, result.Payment.Method);
        Assert.Equal(CurrencyCode.Usd, result.Payment.Currency);
        Assert.Equal("cash", result.Payment.Provider);
        Assert.Equal(string.Empty, result.Payment.Reference);
        Assert.Null(result.Payment.QrPayload);
        Assert.Equal(31570m, result.Payment.AmountKhr);
        Assert.Equal(7.70m, result.Payment.AmountUsd);
        Assert.Equal(10.00m, result.Payment.AmountTendered);
        Assert.Equal(2.30m, result.Payment.ChangeAmount);
        Assert.Equal(9430m, result.Payment.ChangeAmountKhr);
        Assert.Equal(2.30m, result.Payment.ChangeAmountUsd);
        Assert.Equal(1, fx.Receipts.Calls);
        Assert.Equal(1, fx.Transactions.Calls);

        fx.Db.ChangeTracker.Clear();
        var sale = await fx.Db.Sales.Include(s => s.Items).Include(s => s.Payment).SingleAsync();
        Assert.Equal(token, sale.CheckoutToken);
        Assert.Equal(Fixture.CashierId, sale.CashierId);
        Assert.Equal(SaleStatus.Completed, sale.Status);
        Assert.Equal(28700m, sale.SubtotalKhr);
        Assert.Equal(7.00m, sale.SubtotalUsd);
        Assert.Equal(31570m, sale.TotalKhr);
        Assert.Equal(7.70m, sale.TotalUsd);
        Assert.Equal(4100m, sale.ExchangeRateKhrPerUsd);

        var item = Assert.Single(sale.Items);
        Assert.Equal(fx.Rice.Id, item.ProductId);
        Assert.Equal("Thai Jasmine Rice 5kg", item.ProductName);
        Assert.Equal("RICE-5", item.Sku);
        Assert.Equal("8850001000017", item.Barcode);
        Assert.Equal(2, item.Quantity);
        Assert.Equal(14350m, item.UnitPriceKhr);
        Assert.Equal(28700m, item.LineTotalKhr);
        Assert.True(item.IsTaxable);

        Assert.NotNull(sale.Payment);
        Assert.Equal(PaymentMethod.Cash, sale.Payment!.Method);
        Assert.Equal(31570m, sale.Payment.AmountKhr);
        Assert.Equal(7.70m, sale.Payment.AmountUsd);
        Assert.Equal(10.00m, sale.Payment.AmountTendered);
        Assert.Equal(2.30m, sale.Payment.ChangeAmount);
        Assert.Equal(9430m, sale.Payment.ChangeAmountKhr);
        Assert.Equal(2.30m, sale.Payment.ChangeAmountUsd);
        Assert.Equal(fx.Clock.GetUtcNow().UtcDateTime, sale.Payment.PaidAtUtc);

        var product = await fx.Db.Products.SingleAsync(p => p.Id == fx.Rice.Id);
        Assert.Equal(3, product.StockQuantity);
        Assert.Equal(fx.Clock.GetUtcNow().UtcDateTime, product.UpdatedAtUtc);

        var movement = await fx.Db.StockAdjustments.SingleAsync();
        Assert.Equal(fx.Rice.Id, movement.ProductId);
        Assert.Equal(-2, movement.QuantityChange);
        Assert.Equal(5, movement.StockBefore);
        Assert.Equal(3, movement.StockAfter);
        Assert.Equal("Sale BM-20261225-000001", movement.Reason);
        Assert.Equal(Fixture.CashierId, movement.AdjustedByUserId);
    }

    [Fact]
    public async Task Complete_CashKhr_ComputesRielChangeAndUsdEquivalent()
    {
        using var fx = new Fixture();
        var service = fx.CreateService();

        var result = await service.CompleteAsync(
            CompleteRequest(Guid.NewGuid(), Cash(32000m, CurrencyCode.Khr), 0m, (fx.Rice.Id, 2)),
            Fixture.CashierId,
            canApplyDiscount: true);

        Assert.Equal(31570m, result.TotalKhr);
        Assert.Equal(7.70m, result.TotalUsd);
        Assert.Equal(PaymentMethod.Cash, result.Payment.Method);
        Assert.Equal(CurrencyCode.Khr, result.Payment.Currency);
        Assert.Equal(32000m, result.Payment.AmountTendered);
        Assert.Equal(430m, result.Payment.ChangeAmount);
        Assert.Equal(430m, result.Payment.ChangeAmountKhr);
        Assert.Equal(0.10m, result.Payment.ChangeAmountUsd); // 430 / 4100 = 0.10487... => 0.10

        fx.Db.ChangeTracker.Clear();
        var payment = await fx.Db.Payments.SingleAsync();
        Assert.Equal(32000m, payment.AmountTendered);
        Assert.Equal(430m, payment.ChangeAmount);
        Assert.Equal(430m, payment.ChangeAmountKhr);
        Assert.Equal(0.10m, payment.ChangeAmountUsd);
        Assert.Equal(31570m, payment.AmountKhr);
        Assert.Equal(7.70m, payment.AmountUsd);
        Assert.Equal(4100m, payment.ExchangeRateKhrPerUsd);
        Assert.Equal(PaymentStatus.Captured, payment.Status);
    }

    [Theory]
    [InlineData(7.69, CurrencyCode.Usd)]
    [InlineData(0, CurrencyCode.Usd)]
    [InlineData(-1, CurrencyCode.Usd)]
    [InlineData(31569, CurrencyCode.Khr)]
    [InlineData(31570.50, CurrencyCode.Khr)]
    [InlineData(1000000001, CurrencyCode.Usd)]
    public async Task Complete_CashWithInvalidTender_IsRejectedAndPersistsNothing(double tendered, CurrencyCode currency)
    {
        using var fx = new Fixture();
        var service = fx.CreateService();

        await ExpectError(
            () => service.CompleteAsync(
                CompleteRequest(Guid.NewGuid(), Cash((decimal)tendered, currency), 0m, (fx.Rice.Id, 2)),
                Fixture.CashierId,
                true),
            "payment.tenderedAmount",
            422);

        fx.Db.ChangeTracker.Clear();
        Assert.Empty(await fx.Db.Sales.ToListAsync());
        Assert.Empty(await fx.Db.Payments.ToListAsync());
        Assert.Empty(await fx.Db.StockAdjustments.ToListAsync());
        Assert.Equal(5, (await fx.Db.Products.SingleAsync(p => p.Id == fx.Rice.Id)).StockQuantity);
    }

    [Fact]
    public async Task Complete_CashWithoutAmountOrWithInvalidCurrency_IsRejected()
    {
        using var fx = new Fixture();
        var service = fx.CreateService();

        await ExpectError(() => service.CompleteAsync(
            CompleteRequest(Guid.NewGuid(), new PaymentRequest { Method = PaymentMethod.Cash, Currency = CurrencyCode.Usd }, 0m, (fx.Rice.Id, 1)),
            Fixture.CashierId, true), "payment.tenderedAmount");

        await ExpectError(() => service.CompleteAsync(
            CompleteRequest(Guid.NewGuid(), Cash(10m, (CurrencyCode)99), 0m, (fx.Rice.Id, 1)),
            Fixture.CashierId, true), "payment.currency");
    }

    [Fact]
    public async Task Complete_CashDueWithNoChange_IsAccepted()
    {
        using var fx = new Fixture();
        var service = fx.CreateService();

        var result = await service.CompleteAsync(
            CompleteRequest(Guid.NewGuid(), Cash(7.70m), 0m, (fx.Rice.Id, 2)),
            Fixture.CashierId, true);

        Assert.Equal(0m, result.Payment.ChangeAmount);
        Assert.Equal(0m, result.Payment.ChangeAmountKhr);
        Assert.Equal(0m, result.Payment.ChangeAmountUsd);

        var khrDue = await service.CompleteAsync(
            CompleteRequest(Guid.NewGuid(), Cash(31570m, CurrencyCode.Khr), 0m, (fx.Rice.Id, 2)),
            Fixture.CashierId, true);

        Assert.Equal(31570m, khrDue.Payment.AmountTendered);
        Assert.Equal(0m, khrDue.Payment.ChangeAmount);
        Assert.Equal(0m, khrDue.Payment.ChangeAmountKhr);
        Assert.Equal(0m, khrDue.Payment.ChangeAmountUsd);
    }

    [Fact]
    public async Task Complete_DefaultPaymentCurrency_IsKhr()
    {
        using var fx = new Fixture();
        var service = fx.CreateService();

        var result = await service.CompleteAsync(
            CompleteRequest(Guid.NewGuid(), new PaymentRequest
            {
                Method = PaymentMethod.Cash,
                TenderedAmount = 32000m
            }, 0m, (fx.Rice.Id, 2)),
            Fixture.CashierId, true);

        Assert.Equal(CurrencyCode.Khr, result.Payment.Currency);
        Assert.Equal(430m, result.Payment.ChangeAmount);
        Assert.Equal(0.10m, result.Payment.ChangeAmountUsd);
    }

    /* ---------------------------------------------------------------------
       Complete: idempotency and guards
       --------------------------------------------------------------------- */

    [Fact]
    public async Task Complete_RepeatedWithSameToken_ReturnsSameSaleWithoutDoubleStockMovement()
    {
        using var fx = new Fixture();
        var service = fx.CreateService();
        var token = Guid.NewGuid();
        var request = CompleteRequest(token, Cash(10.00m), 0m, (fx.Rice.Id, 2));

        var first = await service.CompleteAsync(request, Fixture.CashierId, true);
        var second = await service.CompleteAsync(request, Fixture.CashierId, true);

        Assert.Equal(first.SaleId, second.SaleId);
        Assert.Equal(first.ReceiptNumber, second.ReceiptNumber);
        Assert.Equal(first.TotalKhr, second.TotalKhr);
        Assert.Equal(first.TotalUsd, second.TotalUsd);
        Assert.Equal(first.Payment.AmountTendered, second.Payment.AmountTendered);
        Assert.Equal(1, fx.Receipts.Calls);
        Assert.Equal(1, fx.Transactions.Calls); // second call returned before opening a transaction

        fx.Db.ChangeTracker.Clear();
        Assert.Equal(1, await fx.Db.Sales.CountAsync());
        Assert.Equal(1, await fx.Db.Payments.CountAsync());
        Assert.Equal(3, (await fx.Db.Products.SingleAsync(p => p.Id == fx.Rice.Id)).StockQuantity);
        Assert.Single(await fx.Db.StockAdjustments.Where(a => a.Reason.StartsWith("Sale ")).ToListAsync());
    }

    [Fact]
    public async Task Complete_TokenReusedByAnotherCashier_IsConflict()
    {
        using var fx = new Fixture();
        var service = fx.CreateService();
        var token = Guid.NewGuid();
        var request = CompleteRequest(token, Cash(10.00m), 0m, (fx.Rice.Id, 2));
        await service.CompleteAsync(request, Fixture.CashierId, true);

        await ExpectError(() => service.CompleteAsync(request, Fixture.OtherCashierId, true), "checkoutToken", 409);

        fx.Db.ChangeTracker.Clear();
        Assert.Equal(1, await fx.Db.Sales.CountAsync());
        Assert.Equal(3, (await fx.Db.Products.SingleAsync(p => p.Id == fx.Rice.Id)).StockQuantity);
    }

    [Fact]
    public async Task Complete_MissingTokenPaymentOrCashier_IsRejected()
    {
        using var fx = new Fixture();
        var service = fx.CreateService();

        await ExpectError(() => service.CompleteAsync(
            CompleteRequest(Guid.Empty, Cash(10m), 0m, (fx.Rice.Id, 1)), Fixture.CashierId, true), "checkoutToken");

        await ExpectError(() => service.CompleteAsync(
            new CheckoutCompleteRequest
            {
                CheckoutToken = Guid.NewGuid(),
                Items = [new CartItemRequest { ProductId = fx.Rice.Id, Quantity = 1 }],
                Payment = null!
            }, Fixture.CashierId, true), "payment");

        await ExpectError(() => service.CompleteAsync(
            CompleteRequest(Guid.NewGuid(), Cash(10m), 0m, (fx.Rice.Id, 1)), "  ", true), "cashier", 401);
    }

    [Fact]
    public async Task Complete_InsufficientStockAtCompletion_IsRejectedAtomically()
    {
        using var fx = new Fixture();
        var service = fx.CreateService();

        await ExpectError(
            () => service.CompleteAsync(
                CompleteRequest(Guid.NewGuid(), Cash(50m), 0m, (fx.Rice.Id, 6)),
                Fixture.CashierId, true),
            "items", 422);

        fx.Db.ChangeTracker.Clear();
        Assert.Empty(await fx.Db.Sales.ToListAsync());
        Assert.Equal(5, (await fx.Db.Products.SingleAsync(p => p.Id == fx.Rice.Id)).StockQuantity);
        Assert.Equal(0, fx.Receipts.Calls); // stock/pricing validation runs before a receipt number is drawn
    }

    [Fact]
    public async Task Complete_CashierCannotApplyDiscount_CashierModeRejectsAndAllowsZero()
    {
        using var fx = new Fixture();
        var service = fx.CreateService();

        await ExpectError(() => service.CompleteAsync(
            CompleteRequest(Guid.NewGuid(), Cash(10m), 10m, (fx.Rice.Id, 2)),
            Fixture.CashierId, canApplyDiscount: false), "discountPercent", 422);

        fx.Db.ChangeTracker.Clear();
        Assert.Empty(await fx.Db.Sales.ToListAsync());

        var ok = await service.CompleteAsync(
            CompleteRequest(Guid.NewGuid(), Cash(10m), 0m, (fx.Rice.Id, 2)),
            Fixture.CashierId, canApplyDiscount: false);
        Assert.Equal(31570m, ok.TotalKhr);
        Assert.Equal(7.70m, ok.TotalUsd);
    }

    /* ---------------------------------------------------------------------
       Complete: card
       --------------------------------------------------------------------- */

    [Fact]
    public async Task Complete_CardWithManualTerminal_RequiresAndStoresTrimmedReference()
    {
        using var fx = new Fixture();
        var service = fx.CreateService();

        var result = await service.CompleteAsync(
            CompleteRequest(Guid.NewGuid(), new PaymentRequest
            {
                Method = PaymentMethod.Card,
                Currency = CurrencyCode.Usd,
                CardReference = "  APR-482913  "
            }, 0m, (fx.Rice.Id, 2)),
            Fixture.CashierId, true);

        Assert.Equal(PaymentMethod.Card, result.Payment.Method);
        Assert.Equal(CurrencyCode.Usd, result.Payment.Currency);
        Assert.Equal("Standalone card terminal (manual entry)", result.Payment.Provider);
        Assert.Equal("APR-482913", result.Payment.Reference);
        Assert.Equal(31570m, result.Payment.AmountKhr);
        Assert.Equal(7.70m, result.Payment.AmountUsd);
        Assert.Equal(7.70m, result.Payment.AmountTendered);
        Assert.Equal(0m, result.Payment.ChangeAmount);
        Assert.Equal(0m, result.Payment.ChangeAmountKhr);
        Assert.Equal(0m, result.Payment.ChangeAmountUsd);
        Assert.Null(fx.Card.LastRequest); // no gateway call when unconfigured
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("A")]
    [InlineData(" A ")]
    public async Task Complete_CardWithManualTerminal_MissingOrShortReference_IsRejected(string? reference)
    {
        using var fx = new Fixture();
        var service = fx.CreateService();

        await ExpectError(() => service.CompleteAsync(
            CompleteRequest(Guid.NewGuid(), new PaymentRequest
            {
                Method = PaymentMethod.Card,
                Currency = CurrencyCode.Usd,
                CardReference = reference
            }, 0m, (fx.Rice.Id, 1)),
            Fixture.CashierId, true), "payment.cardReference", 422);

        Assert.Empty(await fx.Db.Sales.ToListAsync());
    }

    [Fact]
    public async Task Complete_CardWithManualTerminal_TooLongReference_IsRejected()
    {
        using var fx = new Fixture();
        var service = fx.CreateService();

        await ExpectError(() => service.CompleteAsync(
            CompleteRequest(Guid.NewGuid(), new PaymentRequest
            {
                Method = PaymentMethod.Card,
                Currency = CurrencyCode.Usd,
                CardReference = new string('A', 65)
            }, 0m, (fx.Rice.Id, 1)),
            Fixture.CashierId, true), "payment.cardReference", 422);
    }

    [Fact]
    public async Task Complete_CardWithConfiguredGateway_AuthorizesAndStoresGatewayReference()
    {
        using var fx = new Fixture();
        fx.Card.IsConfigured = true;
        fx.Card.Approved = true;
        fx.Card.ProviderName = "Fake Acquirer";
        fx.Card.Reference = "ACQ-9001";
        var service = fx.CreateService();
        var token = Guid.NewGuid();

        var result = await service.CompleteAsync(
            CompleteRequest(token, new PaymentRequest
            {
                Method = PaymentMethod.Card,
                Currency = CurrencyCode.Usd,
                CardReference = "hint-from-terminal"
            }, 0m, (fx.Rice.Id, 2)),
            Fixture.CashierId, true);

        Assert.NotNull(fx.Card.LastRequest);
        Assert.Equal(7.70m, fx.Card.LastRequest!.AmountUsd);
        Assert.Equal(token, fx.Card.LastRequest.CheckoutToken);
        Assert.Equal("hint-from-terminal", fx.Card.LastRequest.ReferenceHint);
        Assert.Equal("Fake Acquirer", result.Payment.Provider);
        Assert.Equal("ACQ-9001", result.Payment.Reference);
        Assert.Equal(31570m, result.Payment.AmountKhr);
        Assert.Equal(7.70m, result.Payment.AmountUsd);
    }

    [Fact]
    public async Task Complete_CardWithConfiguredGateway_DeclineIsRejectedAndNothingPersisted()
    {
        using var fx = new Fixture();
        fx.Card.IsConfigured = true;
        fx.Card.Approved = false;
        fx.Card.DeclineMessage = "Insufficient funds on card.";
        var service = fx.CreateService();

        var ex = await ExpectError(() => service.CompleteAsync(
            CompleteRequest(Guid.NewGuid(), new PaymentRequest
            {
                Method = PaymentMethod.Card,
                Currency = CurrencyCode.Usd
            }, 0m, (fx.Rice.Id, 2)),
            Fixture.CashierId, true), "payment.cardReference", 422);

        Assert.Contains("Insufficient funds", ex.Message, StringComparison.Ordinal);
        fx.Db.ChangeTracker.Clear();
        Assert.Empty(await fx.Db.Sales.ToListAsync());
        Assert.Equal(5, (await fx.Db.Products.SingleAsync(p => p.Id == fx.Rice.Id)).StockQuantity);
    }

    [Fact]
    public async Task Complete_CardInKhr_IsRejected()
    {
        using var fx = new Fixture();
        var service = fx.CreateService();

        await ExpectError(() => service.CompleteAsync(
            CompleteRequest(Guid.NewGuid(), new PaymentRequest
            {
                Method = PaymentMethod.Card,
                Currency = CurrencyCode.Khr,
                CardReference = "APR-1234"
            }, 0m, (fx.Rice.Id, 1)),
            Fixture.CashierId, true), "payment.currency", 422);
    }

    /* ---------------------------------------------------------------------
       Complete: KHQR
       --------------------------------------------------------------------- */

    [Fact]
    public async Task Complete_KhqrUsd_RecordsPayloadBillNumberAndAmount()
    {
        using var fx = new Fixture();
        var service = fx.CreateService();

        var result = await service.CompleteAsync(
            CompleteRequest(Guid.NewGuid(), new PaymentRequest
            {
                Method = PaymentMethod.Khqr,
                Currency = CurrencyCode.Usd,
                QrBillNumber = "BM-KHQR-0001"
            }, 0m, (fx.Rice.Id, 2)),
            Fixture.CashierId, true);

        Assert.Equal(PaymentMethod.Khqr, result.Payment.Method);
        Assert.Equal(CurrencyCode.Usd, result.Payment.Currency);
        Assert.Equal("KHQR dynamic (manual confirmation)", result.Payment.Provider);
        Assert.Equal("BM-KHQR-0001", result.Payment.Reference);
        Assert.Equal(31570m, result.Payment.AmountKhr);
        Assert.Equal(7.70m, result.Payment.AmountUsd);
        Assert.Equal(7.70m, result.Payment.AmountTendered);
        Assert.Equal(0m, result.Payment.ChangeAmount);
        Assert.Equal(0m, result.Payment.ChangeAmountKhr);
        Assert.Equal(0m, result.Payment.ChangeAmountUsd);
        Assert.NotNull(result.Payment.QrPayload);
        Assert.StartsWith("000201010212", result.Payment.QrPayload);
        Assert.Contains("5303840", result.Payment.QrPayload);
        Assert.Contains("54047.70", result.Payment.QrPayload);
        Assert.Contains("0112BM-KHQR-0001", result.Payment.QrPayload);

        fx.Db.ChangeTracker.Clear();
        var payment = await fx.Db.Payments.SingleAsync();
        Assert.Equal("BM-KHQR-0001", payment.ExternalReference);
        Assert.Equal(result.Payment.QrPayload, payment.QrPayload);
        Assert.Equal(31570m, payment.AmountKhr);
        Assert.Equal(7.70m, payment.AmountUsd);
        Assert.Equal(7.70m, payment.AmountTendered);
        Assert.Equal(0m, payment.ChangeAmount);
    }

    [Fact]
    public async Task Complete_KhqrKhr_ChargesWholeRielTotal()
    {
        using var fx = new Fixture();
        var service = fx.CreateService();

        var result = await service.CompleteAsync(
            CompleteRequest(Guid.NewGuid(), new PaymentRequest
            {
                Method = PaymentMethod.Khqr,
                Currency = CurrencyCode.Khr,
                QrBillNumber = "BM-KHQR-KHR1"
            }, 0m, (fx.Rice.Id, 2)),
            Fixture.CashierId, true);

        Assert.Equal(CurrencyCode.Khr, result.Payment.Currency);
        Assert.Equal(31570m, result.Payment.AmountKhr);
        Assert.Equal(7.70m, result.Payment.AmountUsd);
        Assert.Equal(31570m, result.Payment.AmountTendered);
        Assert.Contains("5303116", result.Payment.QrPayload);
        Assert.Contains("540531570", result.Payment.QrPayload);
    }

    [Fact]
    public async Task Complete_KhqrWithoutBillNumber_GeneratesValidBillNumber()
    {
        using var fx = new Fixture();
        var service = fx.CreateService();

        var result = await service.CompleteAsync(
            CompleteRequest(Guid.NewGuid(), new PaymentRequest
            {
                Method = PaymentMethod.Khqr,
                Currency = CurrencyCode.Usd
            }, 0m, (fx.Rice.Id, 1)),
            Fixture.CashierId, true);

        Assert.Matches("^BM\\d{12}\\d{3}$", result.Payment.Reference);
        Assert.Contains("01" + result.Payment.Reference.Length.ToString("00", CultureInfo.InvariantCulture) + result.Payment.Reference, result.Payment.QrPayload);
    }

    [Fact]
    public async Task Complete_KhqrWithInvalidBillOrDisabledConfig_IsRejected()
    {
        using var fx = new Fixture();
        var service = fx.CreateService();

        await ExpectError(() => service.CompleteAsync(
            CompleteRequest(Guid.NewGuid(), new PaymentRequest
            {
                Method = PaymentMethod.Khqr,
                Currency = CurrencyCode.Usd,
                QrBillNumber = "x"
            }, 0m, (fx.Rice.Id, 1)),
            Fixture.CashierId, true), "payment.qrBillNumber", 422);

        await ExpectError(() => service.CompleteAsync(
            CompleteRequest(Guid.NewGuid(), new PaymentRequest
            {
                Method = PaymentMethod.Khqr,
                Currency = (CurrencyCode)99,
                QrBillNumber = "BM-OK-0001"
            }, 0m, (fx.Rice.Id, 1)),
            Fixture.CashierId, true), "payment.currency", 422);

        fx.Settings.KhqrEnabled = false;
        await ExpectError(() => service.CompleteAsync(
            CompleteRequest(Guid.NewGuid(), new PaymentRequest
            {
                Method = PaymentMethod.Khqr,
                Currency = CurrencyCode.Usd,
                QrBillNumber = "BM-OK-0001"
            }, 0m, (fx.Rice.Id, 1)),
            Fixture.CashierId, true), "payment.method", 422);

        fx.Db.ChangeTracker.Clear();
        Assert.Empty(await fx.Db.Sales.ToListAsync());
        Assert.Equal(5, (await fx.Db.Products.SingleAsync(p => p.Id == fx.Rice.Id)).StockQuantity);
    }

    [Fact]
    public async Task Complete_UnknownPaymentMethod_IsRejected()
    {
        using var fx = new Fixture();
        var service = fx.CreateService();

        await ExpectError(() => service.CompleteAsync(
            CompleteRequest(Guid.NewGuid(), new PaymentRequest { Method = (PaymentMethod)99, TenderedAmount = 10m }, 0m, (fx.Rice.Id, 1)),
            Fixture.CashierId, true), "payment.method", 422);
    }

    [Fact]
    public async Task Quote_WithBranch_RestrictsProductsToBranchAndSharedCatalogue()
    {
        using var fx = new Fixture();
        var now = fx.Clock.GetUtcNow().UtcDateTime;
        var main = new Branch { Name = "Main Branch", IsActive = true, CreatedAtUtc = now, UpdatedAtUtc = now };
        var kork = new Branch { Name = "Tuol Kork Branch", IsActive = true, CreatedAtUtc = now, UpdatedAtUtc = now };
        var closed = new Branch { Name = "Closed Branch", IsActive = false, CreatedAtUtc = now, UpdatedAtUtc = now };
        fx.Db.Branches.AddRange(main, kork, closed);
        fx.Db.SaveChanges();
        fx.Rice.BranchId = main.Id;
        fx.Db.SaveChanges();
        var service = fx.CreateService();

        // Eggs is shared (null BranchId), so it can be sold at any branch.
        var shared = QuoteRequest(0m, (fx.Eggs.Id, 1));
        shared.BranchId = kork.Id;
        var sharedQuote = await service.QuoteAsync(shared, canApplyDiscount: false);
        Assert.Equal(9840m, sharedQuote.TotalKhr);

        // Rice belongs to Main Branch, so Tuol Kork rejects it.
        var wrongBranch = QuoteRequest(0m, (fx.Rice.Id, 1));
        wrongBranch.BranchId = kork.Id;
        await ExpectError(() => service.QuoteAsync(wrongBranch, canApplyDiscount: true), "items", 422);

        var ownBranch = QuoteRequest(0m, (fx.Rice.Id, 1));
        ownBranch.BranchId = main.Id;
        var ownQuote = await service.QuoteAsync(ownBranch, canApplyDiscount: true);
        Assert.Equal(15785m, ownQuote.TotalKhr);

        var inactiveBranch = QuoteRequest(0m, (fx.Eggs.Id, 1));
        inactiveBranch.BranchId = closed.Id;
        await ExpectError(() => service.QuoteAsync(inactiveBranch, canApplyDiscount: false), "branchId", 422);
    }

    [Fact]
    public async Task Complete_WithBranch_RecordsSaleBranchAndRejectsProductFromAnotherBranch()
    {
        using var fx = new Fixture();
        var now = fx.Clock.GetUtcNow().UtcDateTime;
        var main = new Branch { Name = "Main Branch", IsActive = true, CreatedAtUtc = now, UpdatedAtUtc = now };
        var kork = new Branch { Name = "Tuol Kork Branch", IsActive = true, CreatedAtUtc = now, UpdatedAtUtc = now };
        fx.Db.Branches.AddRange(main, kork);
        fx.Db.SaveChanges();
        fx.Rice.BranchId = main.Id;
        fx.Db.SaveChanges();
        var service = fx.CreateService();

        var rejected = CompleteRequest(Guid.NewGuid(), Cash(16000m, CurrencyCode.Khr), 0m, (fx.Rice.Id, 1));
        rejected.BranchId = kork.Id;
        await ExpectError(() => service.CompleteAsync(rejected, Fixture.CashierId, canApplyDiscount: true), "items", 422);
        Assert.Empty(await fx.Db.Sales.ToListAsync());
        Assert.Equal(5, (await fx.Db.Products.SingleAsync(p => p.Id == fx.Rice.Id)).StockQuantity);

        var accepted = CompleteRequest(Guid.NewGuid(), Cash(16000m, CurrencyCode.Khr), 0m, (fx.Rice.Id, 1));
        accepted.BranchId = main.Id;
        var result = await service.CompleteAsync(accepted, Fixture.CashierId, canApplyDiscount: true);

        var sale = await fx.Db.Sales.SingleAsync(s => s.Id == result.SaleId);
        Assert.Equal(main.Id, sale.BranchId);
        Assert.Equal(15785m, result.TotalKhr);
    }
}
