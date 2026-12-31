namespace LightWeightPOS.Domain.Entities;

/// <summary>
/// Singleton row (Id = 1) holding editable store, tax, FX, discount and KHQR configuration.
/// Secrets (connection strings, seed passwords) are never stored here.
/// </summary>
public sealed class StoreSettings
{
    public const int SingletonId = 1;

    public int Id { get; set; } = SingletonId;

    public string StoreName { get; set; } = "Borey Mart";
    public string Address { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string ReceiptFooter { get; set; } = "Thank you for shopping with us!";
    public string ReceiptPrefix { get; set; } = "BM";

    /// <summary>Optional store logo path (relative to wwwroot) shown on receipts and in the sidebar.</summary>
    public string? LogoPath { get; set; }

    /// <summary>Receipt number template, e.g. "{PREFIX}-{DATE}-{SEQ:000000}". Supports {PREFIX}, {DATE}, {SEQ}.</summary>
    public string ReceiptNumberFormat { get; set; } = "{PREFIX}-{DATE}-{SEQ:000000}";

    public decimal TaxRatePercent { get; set; } = 10m;
    public decimal ExchangeRateKhrPerUsd { get; set; } = 4100m;
    public decimal MaxManualDiscountPercent { get; set; } = 30m;

    // --- Configurable password/security policy ---
    /// <summary>Minimum password length (enforced when creating/resetting passwords).</summary>
    public int PasswordMinLength { get; set; } = 10;
    /// <summary>Require at least one uppercase letter.</summary>
    public bool PasswordRequireUppercase { get; set; } = true;
    /// <summary>Require at least one lowercase letter.</summary>
    public bool PasswordRequireLowercase { get; set; } = true;
    /// <summary>Require at least one digit.</summary>
    public bool PasswordRequireDigit { get; set; } = true;
    /// <summary>Require at least one non-alphanumeric character.</summary>
    public bool PasswordRequireNonAlphanumeric { get; set; } = true;
    /// <summary>Maximum failed sign-in attempts before temporary lockout.</summary>
    public int MaxFailedLoginAttempts { get; set; } = 5;
    /// <summary>Lockout duration in minutes.</summary>
    public int LockoutMinutes { get; set; } = 5;

    public bool KhqrEnabled { get; set; } = true;
    public string KhqrBakongAccountId { get; set; } = string.Empty;
    public string KhqrMerchantName { get; set; } = "Borey Mart";
    public string KhqrMerchantCity { get; set; } = "Phnom Penh";
    public string KhqrMobileNumber { get; set; } = string.Empty;
    public string KhqrStoreLabel { get; set; } = "Borey Mart";
    public string KhqrTerminalLabel { get; set; } = "COUNTER 1";
    public string KhqrMerchantCategoryCode { get; set; } = "5999";

    public DateTime UpdatedAtUtc { get; set; }
}
