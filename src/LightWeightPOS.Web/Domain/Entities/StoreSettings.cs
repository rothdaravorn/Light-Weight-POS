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

    public decimal TaxRatePercent { get; set; } = 10m;
    public decimal ExchangeRateKhrPerUsd { get; set; } = 4100m;
    public decimal MaxManualDiscountPercent { get; set; } = 30m;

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
