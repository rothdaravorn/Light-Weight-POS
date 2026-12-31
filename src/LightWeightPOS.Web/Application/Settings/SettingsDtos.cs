using System.Globalization;

namespace LightWeightPOS.Application.Settings;

public sealed class StoreSettingsUpdate
{
    public string StoreName { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string ReceiptFooter { get; set; } = string.Empty;
    public string ReceiptPrefix { get; set; } = string.Empty;
    public string ReceiptNumberFormat { get; set; } = StoreSettingsDefaults.DefaultReceiptNumberFormat;

    public decimal TaxRatePercent { get; set; }
    public decimal ExchangeRateKhrPerUsd { get; set; }
    public decimal MaxManualDiscountPercent { get; set; }

    public bool KhqrEnabled { get; set; }
    public string KhqrBakongAccountId { get; set; } = string.Empty;
    public string KhqrMerchantName { get; set; } = string.Empty;
    public string KhqrMerchantCity { get; set; } = string.Empty;
    public string KhqrMobileNumber { get; set; } = string.Empty;
    public string KhqrStoreLabel { get; set; } = string.Empty;
    public string KhqrTerminalLabel { get; set; } = string.Empty;
    public string KhqrMerchantCategoryCode { get; set; } = string.Empty;

    // Configurable security/password policy
    public int PasswordMinLength { get; set; } = 10;
    public bool PasswordRequireUppercase { get; set; } = true;
    public bool PasswordRequireLowercase { get; set; } = true;
    public bool PasswordRequireDigit { get; set; } = true;
    public bool PasswordRequireNonAlphanumeric { get; set; } = true;
    public int MaxFailedLoginAttempts { get; set; } = 5;
    public int LockoutMinutes { get; set; } = 5;
}

public static class StoreSettingsDefaults
{
    public static readonly DateTime SeedEpochUtc = new(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    public const string DefaultReceiptNumberFormat = ReceiptNumberFormatter.DefaultFormat;

    public static LightWeightPOS.Domain.Entities.StoreSettings CreateDefault(DateTime utcNow) => new()
    {
        Id = LightWeightPOS.Domain.Entities.StoreSettings.SingletonId,
        StoreName = "Borey Mart",
        Address = "No. 18, Street 271, Sangkat Tuol Tompoung, Phnom Penh",
        Phone = "+855 23 555 0188",
        ReceiptFooter = "Thank you for shopping with your neighbors!",
        ReceiptPrefix = "BM",
        ReceiptNumberFormat = DefaultReceiptNumberFormat,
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
        PasswordMinLength = 10,
        PasswordRequireUppercase = true,
        PasswordRequireLowercase = true,
        PasswordRequireDigit = true,
        PasswordRequireNonAlphanumeric = true,
        MaxFailedLoginAttempts = 5,
        LockoutMinutes = 5,
        UpdatedAtUtc = utcNow
    };

    public static string NormalizeReceiptFormat(string? format)
    {
        var trimmed = (format ?? string.Empty).Trim();
        return ReceiptNumberFormatter.Validate(trimmed).Count == 0 ? trimmed : DefaultReceiptNumberFormat;
    }

    public static string NormalizePrefix(string? prefix)
    {
        var cleaned = new string((prefix ?? string.Empty).Trim().ToUpperInvariant().Where(char.IsLetter).ToArray());
        if (cleaned.Length is < 2 or > 4)
        {
            return "BM";
        }

        return cleaned;
    }

    public static string FormatAccount(string? value) => (value ?? string.Empty).Trim().ToLower(CultureInfo.InvariantCulture);
}
