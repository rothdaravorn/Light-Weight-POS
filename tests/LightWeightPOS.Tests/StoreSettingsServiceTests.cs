using LightWeightPOS.Application.Common;
using LightWeightPOS.Application.Settings;
using LightWeightPOS.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace LightWeightPOS.Tests;

public sealed class StoreSettingsServiceTests
{
    private static StoreSettingsUpdate ValidUpdate() => new()
    {
        StoreName = "Borey Mart",
        Address = "No. 18, Street 271, Phnom Penh",
        Phone = "+855 23 555 0188",
        ReceiptFooter = "Thank you for shopping with your neighbors!",
        ReceiptPrefix = "bm",
        TaxRatePercent = 10m,
        ExchangeRateKhrPerUsd = 4100m,
        MaxManualDiscountPercent = 30m,
        KhqrEnabled = true,
        KhqrBakongAccountId = "BoreyMart@ACLEDA",
        KhqrMerchantName = "Borey Mart",
        KhqrMerchantCity = "Phnom Penh",
        KhqrMobileNumber = "855235550188",
        KhqrStoreLabel = "BOREY MART",
        KhqrTerminalLabel = "COUNTER 1",
        KhqrMerchantCategoryCode = "5999"
    };

    private static (StoreSettingsService Service, ApplicationDbContext Db, FixedTimeProvider Clock) Create()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"settings-{Guid.NewGuid()}")
            .Options;
        var db = new ApplicationDbContext(options);
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 25, 8, 0, 0, TimeSpan.Zero));
        var service = new StoreSettingsService(db, clock, NullLogger<StoreSettingsService>.Instance);
        return (service, db, clock);
    }

    [Fact]
    public void Validate_ValidUpdate_HasNoErrors()
    {
        Assert.Empty(StoreSettingsService.Validate(ValidUpdate()));
    }

    [Fact]
    public void Validate_AcceptsDisabledKhqrWithBlankAccount()
    {
        var input = ValidUpdate();
        input.KhqrEnabled = false;
        input.KhqrBakongAccountId = "";

        Assert.Empty(StoreSettingsService.Validate(input));
    }

    [Fact]
    public void Validate_ReportsAllRelevantFieldErrors()
    {
        var input = new StoreSettingsUpdate
        {
            StoreName = " ",
            Address = new string('a', 201),
            Phone = new string('1', 31),
            ReceiptFooter = new string('f', 161),
            ReceiptPrefix = "B",
            TaxRatePercent = 100.01m,
            ExchangeRateKhrPerUsd = 0.5m,
            MaxManualDiscountPercent = -0.5m,
            KhqrEnabled = true,
            KhqrBakongAccountId = "not-an-account",
            KhqrMerchantName = "បូរី ម៉ាត",
            KhqrMerchantCity = "",
            KhqrMobileNumber = "abc-123",
            KhqrStoreLabel = new string('s', 26),
            KhqrTerminalLabel = "Counter #1!",
            KhqrMerchantCategoryCode = "59A9"
        };

        var errors = StoreSettingsService.Validate(input);

        Assert.Equal(
            new HashSet<string>(StringComparer.Ordinal)
            {
                "StoreName", "Address", "Phone", "ReceiptFooter", "ReceiptPrefix",
                "TaxRatePercent", "ExchangeRateKhrPerUsd", "MaxManualDiscountPercent",
                "KhqrBakongAccountId", "KhqrMerchantName", "KhqrMerchantCity",
                "KhqrMobileNumber", "KhqrStoreLabel", "KhqrTerminalLabel", "KhqrMerchantCategoryCode"
            },
            errors.Keys.ToHashSet(StringComparer.Ordinal));
        Assert.All(errors.Values, messages => Assert.NotEmpty(messages));
    }

    [Theory]
    [InlineData("", "KhqrBakongAccountId", 1)] // enabled + blank account is invalid
    [InlineData("a@b", "KhqrBakongAccountId", 1)]
    [InlineData("Khmer បូរី", "KhqrMerchantName", 1)]
    public void Validate_SingleFieldProblems_AreReportedOnTheRightKey(string value, string key, int _)
    {
        var input = ValidUpdate();
        switch (key)
        {
            case "KhqrBakongAccountId":
                input.KhqrBakongAccountId = value;
                break;
            case "KhqrMerchantName":
                input.KhqrMerchantName = value;
                break;
        }

        var errors = StoreSettingsService.Validate(input);

        Assert.True(errors.ContainsKey(key));
    }

    [Fact]
    public void Validate_BoundaryValues_AreAccepted()
    {
        var input = ValidUpdate();
        input.TaxRatePercent = 0m;
        input.ExchangeRateKhrPerUsd = 1m;
        input.MaxManualDiscountPercent = 100m;
        input.KhqrMobileNumber = "";
        Assert.Empty(StoreSettingsService.Validate(input));

        input.TaxRatePercent = 100m;
        input.ExchangeRateKhrPerUsd = 100_000m;
        input.MaxManualDiscountPercent = 0m;
        Assert.Empty(StoreSettingsService.Validate(input));
    }

    [Fact]
    public async Task GetAsync_CreatesDefaultSettingsWhenMissing()
    {
        var (service, db, clock) = Create();

        var settings = await service.GetAsync();

        Assert.Equal(1, settings.Id);
        Assert.Equal("Borey Mart", settings.StoreName);
        Assert.Equal(10m, settings.TaxRatePercent);
        Assert.Equal(4100m, settings.ExchangeRateKhrPerUsd);
        Assert.Equal("BM", settings.ReceiptPrefix);
        Assert.Equal("boreymart@acleda", settings.KhqrBakongAccountId);
        Assert.Equal(clock.GetUtcNow().UtcDateTime, settings.UpdatedAtUtc);
        Assert.Equal(1, await db.StoreSettings.CountAsync());
    }

    [Fact]
    public async Task UpdateAsync_InvalidInput_DoesNotPersistChanges()
    {
        var (service, db, _) = Create();
        var original = await service.GetAsync();

        var input = ValidUpdate();
        input.StoreName = "";
        input.TaxRatePercent = 999m;
        var result = await service.UpdateAsync(input);

        Assert.False(result.Succeeded);
        Assert.True(result.Errors.ContainsKey("StoreName"));
        Assert.True(result.Errors.ContainsKey("TaxRatePercent"));
        db.ChangeTracker.Clear();
        var stored = await db.StoreSettings.SingleAsync();
        Assert.Equal("Borey Mart", stored.StoreName);
        Assert.Equal(10m, stored.TaxRatePercent);
        Assert.Equal(original.UpdatedAtUtc, stored.UpdatedAtUtc);
    }

    [Fact]
    public async Task UpdateAsync_ValidInput_NormalizesAndPersists()
    {
        var (service, db, clock) = Create();
        await service.GetAsync();
        var later = new DateTimeOffset(2026, 12, 25, 9, 45, 0, TimeSpan.Zero);
        clock.SetUtcNow(later);

        var input = ValidUpdate();
        input.StoreName = "  Borey Mart Toul Kork  ";
        input.ReceiptPrefix = " bmx ";
        input.KhqrBakongAccountId = "  BoreyMart@ACLEDA  ";
        input.TaxRatePercent = 7.345m;
        input.ExchangeRateKhrPerUsd = 4099.123456m;
        input.MaxManualDiscountPercent = 12.345m;
        var result = await service.UpdateAsync(input);

        Assert.True(result.Succeeded);

        db.ChangeTracker.Clear();
        var stored = await db.StoreSettings.SingleAsync();
        Assert.Equal("Borey Mart Toul Kork", stored.StoreName);
        Assert.Equal("BMX", stored.ReceiptPrefix);
        Assert.Equal("boreymart@acleda", stored.KhqrBakongAccountId);
        Assert.Equal(7.35m, stored.TaxRatePercent);
        Assert.Equal(4099.1235m, stored.ExchangeRateKhrPerUsd);
        Assert.Equal(12.35m, stored.MaxManualDiscountPercent);
        Assert.Equal(later.UtcDateTime, stored.UpdatedAtUtc);

        input.ReceiptPrefix = "pos";
        result = await service.UpdateAsync(input);
        Assert.True(result.Succeeded);
        db.ChangeTracker.Clear();
        Assert.Equal("POS", (await db.StoreSettings.SingleAsync()).ReceiptPrefix);
    }

    [Theory]
    [InlineData("bm", "BM")]
    [InlineData(" bm ", "BM")]
    [InlineData("shop", "SHOP")]
    [InlineData("ab1", "AB")]
    [InlineData("a", "BM")]
    [InlineData("abcde", "BM")] // more than four letters falls back to the safe default
    [InlineData("12", "BM")]
    [InlineData(null, "BM")]
    public void NormalizePrefix_KeepsTwoToFourLettersUppercase(string? input, string expected)
    {
        Assert.Equal(expected, StoreSettingsDefaults.NormalizePrefix(input));
    }

    [Fact]
    public async Task UpdateAsync_CanDisableKhqrAndClearAccount()
    {
        var (service, db, _) = Create();
        await service.GetAsync();

        var input = ValidUpdate();
        input.KhqrEnabled = false;
        input.KhqrBakongAccountId = "";
        var result = await service.UpdateAsync(input);

        Assert.True(result.Succeeded);
        db.ChangeTracker.Clear();
        var stored = await db.StoreSettings.SingleAsync();
        Assert.False(stored.KhqrEnabled);
        Assert.Equal("", stored.KhqrBakongAccountId);
    }
}
