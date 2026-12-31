using LightWeightPOS.Application.Settings;

namespace LightWeightPOS.Tests;

public sealed class ReceiptNumberFormatterTests
{
    private static readonly DateTime SampleDate = new(2026, 12, 30);

    [Fact]
    public void DefaultFormat_RendersPrefixDateAndPaddedSequence()
    {
        var result = ReceiptNumberFormatter.Format("{PREFIX}-{DATE}-{SEQ:000000}", "BM", SampleDate, 42);
        Assert.Equal("BM-20261230-000042", result);
    }

    [Fact]
    public void CustomFormats_SupportDateFormatAndFreeText()
    {
        Assert.Equal("RCPT/30-12-26/00001",
            ReceiptNumberFormatter.Format("{PREFIX}/{DATE:dd-MM-yy}/{SEQ:00000}", "RCPT", SampleDate, 1));
        Assert.Equal("INV-20261230-7",
            ReceiptNumberFormatter.Format("INV-{DATE}-{SEQ}", "INV", SampleDate, 7));
    }

    [Fact]
    public void Format_WithoutPlaceholders_StillReturnsTemplate()
    {
        Assert.Equal("SIMPLE", ReceiptNumberFormatter.Format("SIMPLE", "BM", SampleDate, 3));
    }

    [Fact]
    public void Validate_AcceptsDefaultAndValidCustomTemplates()
    {
        Assert.Empty(ReceiptNumberFormatter.Validate("{PREFIX}-{DATE}-{SEQ:000000}"));
        Assert.Empty(ReceiptNumberFormatter.Validate("{PREFIX}/{DATE:yyMMdd}/{SEQ:00000}"));
    }

    [Fact]
    public void Validate_RejectsMissingSequence()
    {
        var errors = ReceiptNumberFormatter.Validate("{PREFIX}-{DATE}");
        Assert.Contains("ReceiptNumberFormat", errors.Keys);
    }

    [Fact]
    public void Validate_RejectsUnknownPlaceholder()
    {
        var errors = ReceiptNumberFormatter.Validate("{PREFIX}-{DATE}-{SEQ:00000}-{BRANCH}");
        Assert.Contains("ReceiptNumberFormat", errors.Keys);
    }

    [Fact]
    public void Validate_RejectsTooLongRenderedNumber()
    {
        var errors = ReceiptNumberFormatter.Validate("{PREFIX}-{DATE:yyyyyyyyyyyyyyyyyyyyyyyyyyyy}-{SEQ:00000}");
        Assert.Contains("ReceiptNumberFormat", errors.Keys);
    }

    [Fact]
    public void SettingsValidation_RejectsOutOfRangeSecurityPolicy()
    {
        var input = new StoreSettingsUpdate
        {
            StoreName = "Borey Mart",
            ReceiptPrefix = "BM",
            ReceiptNumberFormat = "{PREFIX}-{DATE}-{SEQ:000000}",
            ExchangeRateKhrPerUsd = 4100m,
            KhqrMerchantName = "Borey Mart",
            KhqrMerchantCity = "Phnom Penh",
            KhqrStoreLabel = "Borey Mart",
            KhqrTerminalLabel = "COUNTER 1",
            KhqrMerchantCategoryCode = "5999",
            PasswordMinLength = 2,
            MaxFailedLoginAttempts = 0,
            LockoutMinutes = 0
        };

        var errors = StoreSettingsService.Validate(input);
        Assert.Contains("PasswordMinLength", errors.Keys);
        Assert.Contains("MaxFailedLoginAttempts", errors.Keys);
        Assert.Contains("LockoutMinutes", errors.Keys);
    }
}
