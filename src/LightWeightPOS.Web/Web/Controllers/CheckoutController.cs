using LightWeightPOS.Application.Categories;
using LightWeightPOS.Application.Payments;
using LightWeightPOS.Application.Settings;
using LightWeightPOS.Authorization;
using LightWeightPOS.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LightWeightPOS.Web.Controllers;

[Authorize]
public sealed class CheckoutController : Controller
{
    private readonly StoreSettingsService _settings;
    private readonly CategoryService _categories;
    private readonly ICardPaymentGateway _cardGateway;

    public CheckoutController(StoreSettingsService settings, CategoryService categories, ICardPaymentGateway cardGateway)
    {
        _settings = settings;
        _categories = categories;
        _cardGateway = cardGateway;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var settings = await _settings.GetAsync(cancellationToken);
        var viewModel = new CheckoutPageViewModel
        {
            Categories = await _categories.GetOptionsAsync(includeInactive: false, cancellationToken),
            ExchangeRateKhrPerUsd = settings.ExchangeRateKhrPerUsd,
            TaxRatePercent = settings.TaxRatePercent,
            MaxManualDiscountPercent = settings.MaxManualDiscountPercent,
            CanApplyDiscount = User.IsInRole(Roles.Manager) || User.IsInRole(Roles.Administrator),
            KhqrEnabled = settings.KhqrEnabled && !string.IsNullOrWhiteSpace(settings.KhqrBakongAccountId),
            CardGatewayConfigured = _cardGateway.IsConfigured,
            CardProviderName = _cardGateway.ProviderName,
            StoreName = settings.StoreName
        };

        return View(viewModel);
    }
}
