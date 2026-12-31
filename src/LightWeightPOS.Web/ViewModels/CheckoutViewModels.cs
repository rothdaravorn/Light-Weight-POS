using LightWeightPOS.Application.Branches;
using LightWeightPOS.Application.Categories;

namespace LightWeightPOS.Web.ViewModels;

public sealed class CheckoutPageViewModel
{
    public IReadOnlyList<CategoryOption> Categories { get; init; } = [];
    public IReadOnlyList<BranchOption> Branches { get; init; } = [];
    public long? SelectedBranchId { get; init; }
    public decimal ExchangeRateKhrPerUsd { get; init; }
    public decimal TaxRatePercent { get; init; }
    public decimal MaxManualDiscountPercent { get; init; }
    public bool CanApplyDiscount { get; init; }
    public bool KhqrEnabled { get; init; }
    public bool CardGatewayConfigured { get; init; }
    public string CardProviderName { get; init; } = string.Empty;
    public string StoreName { get; init; } = string.Empty;
}
