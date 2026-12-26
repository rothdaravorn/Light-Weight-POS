using System.ComponentModel.DataAnnotations;

namespace LightWeightPOS.Web.ViewModels;

public sealed class SettingsViewModel
{
    [Required(ErrorMessage = "Enter the store name.")]
    [StringLength(100)]
    [Display(Name = "Store name")]
    public string StoreName { get; set; } = string.Empty;

    [StringLength(200)]
    [Display(Name = "Address")]
    public string Address { get; set; } = string.Empty;

    [StringLength(30)]
    [Display(Name = "Phone")]
    public string Phone { get; set; } = string.Empty;

    [StringLength(160)]
    [Display(Name = "Receipt footer")]
    public string ReceiptFooter { get; set; } = string.Empty;

    [Required(ErrorMessage = "Enter a receipt prefix.")]
    [RegularExpression("^[A-Za-z]{2,4}$", ErrorMessage = "Use 2–4 letters.")]
    [Display(Name = "Receipt prefix")]
    public string ReceiptPrefix { get; set; } = "BM";

    [Range(0, 100, ErrorMessage = "Tax rate must be between 0 and 100.")]
    [Display(Name = "Tax rate (%)")]
    public decimal TaxRatePercent { get; set; }

    [Range(1, 100000, ErrorMessage = "Exchange rate must be between 1 and 100,000.")]
    [Display(Name = "Exchange rate (KHR per 1 USD)")]
    public decimal ExchangeRateKhrPerUsd { get; set; }

    [Range(0, 100, ErrorMessage = "Maximum discount must be between 0 and 100.")]
    [Display(Name = "Maximum manual discount (%)")]
    public decimal MaxManualDiscountPercent { get; set; }

    [Display(Name = "Accept KHQR payments")]
    public bool KhqrEnabled { get; set; }

    [Required(ErrorMessage = "Enter the Bakong account ID.")]
    [StringLength(64)]
    [Display(Name = "Bakong account ID")]
    public string KhqrBakongAccountId { get; set; } = string.Empty;

    [Required(ErrorMessage = "Enter the merchant name.")]
    [StringLength(25)]
    [Display(Name = "Merchant name (max 25)")]
    public string KhqrMerchantName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Enter the merchant city.")]
    [StringLength(15)]
    [Display(Name = "Merchant city (max 15)")]
    public string KhqrMerchantCity { get; set; } = string.Empty;

    [StringLength(25)]
    [Display(Name = "Mobile number (optional)")]
    public string KhqrMobileNumber { get; set; } = string.Empty;

    [Required(ErrorMessage = "Enter a store label.")]
    [StringLength(25)]
    [Display(Name = "Store label (max 25)")]
    public string KhqrStoreLabel { get; set; } = string.Empty;

    [Required(ErrorMessage = "Enter a terminal label.")]
    [StringLength(25)]
    [Display(Name = "Terminal label (max 25)")]
    public string KhqrTerminalLabel { get; set; } = string.Empty;

    [Required(ErrorMessage = "Enter a merchant category code.")]
    [RegularExpression("^[0-9]{4}$", ErrorMessage = "Use a 4-digit merchant category code.")]
    [Display(Name = "Merchant category code (MCC)")]
    public string KhqrMerchantCategoryCode { get; set; } = "5999";

    // Read-only integration status shown beside the form.
    public bool CardGatewayConfigured { get; set; }
    public string CardProviderName { get; set; } = string.Empty;
}
