using LightWeightPOS.Web.Helpers;
using LightWeightPOS.Application.Payments;
using LightWeightPOS.Application.Settings;
using LightWeightPOS.Authorization;
using LightWeightPOS.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LightWeightPOS.Web.Controllers;

[Authorize(Roles = Roles.Administrator)]
public sealed class SettingsController : AppController
{
    private readonly StoreSettingsService _settings;
    private readonly ICardPaymentGateway _cardGateway;

    public SettingsController(StoreSettingsService settings, ICardPaymentGateway cardGateway)
    {
        _settings = settings;
        _cardGateway = cardGateway;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var settings = await _settings.GetAsync(cancellationToken);
        return View(ToViewModel(settings));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Index(SettingsViewModel model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            PopulateIntegrationStatus(model);
            return View(model);
        }

        var result = await _settings.UpdateAsync(new StoreSettingsUpdate
        {
            StoreName = model.StoreName,
            Address = model.Address,
            Phone = model.Phone,
            ReceiptFooter = model.ReceiptFooter,
            ReceiptPrefix = model.ReceiptPrefix,
            TaxRatePercent = model.TaxRatePercent,
            ExchangeRateKhrPerUsd = model.ExchangeRateKhrPerUsd,
            MaxManualDiscountPercent = model.MaxManualDiscountPercent,
            KhqrEnabled = model.KhqrEnabled,
            KhqrBakongAccountId = model.KhqrBakongAccountId,
            KhqrMerchantName = model.KhqrMerchantName,
            KhqrMerchantCity = model.KhqrMerchantCity,
            KhqrMobileNumber = model.KhqrMobileNumber,
            KhqrStoreLabel = model.KhqrStoreLabel,
            KhqrTerminalLabel = model.KhqrTerminalLabel,
            KhqrMerchantCategoryCode = model.KhqrMerchantCategoryCode
        }, cancellationToken);

        if (!result.Succeeded)
        {
            AddErrors(result);
            PopulateIntegrationStatus(model);
            return View(model);
        }

        FlashSuccess("Store settings saved. New sales use the updated tax, exchange rate and KHQR details.");
        return RedirectToAction(nameof(Index));
    }

    private SettingsViewModel ToViewModel(LightWeightPOS.Domain.Entities.StoreSettings settings)
    {
        var model = new SettingsViewModel
        {
            StoreName = settings.StoreName,
            Address = settings.Address,
            Phone = settings.Phone,
            ReceiptFooter = settings.ReceiptFooter,
            ReceiptPrefix = settings.ReceiptPrefix,
            TaxRatePercent = settings.TaxRatePercent,
            ExchangeRateKhrPerUsd = settings.ExchangeRateKhrPerUsd,
            MaxManualDiscountPercent = settings.MaxManualDiscountPercent,
            KhqrEnabled = settings.KhqrEnabled,
            KhqrBakongAccountId = settings.KhqrBakongAccountId,
            KhqrMerchantName = settings.KhqrMerchantName,
            KhqrMerchantCity = settings.KhqrMerchantCity,
            KhqrMobileNumber = settings.KhqrMobileNumber,
            KhqrStoreLabel = settings.KhqrStoreLabel,
            KhqrTerminalLabel = settings.KhqrTerminalLabel,
            KhqrMerchantCategoryCode = settings.KhqrMerchantCategoryCode
        };
        PopulateIntegrationStatus(model);
        return model;
    }

    private void PopulateIntegrationStatus(SettingsViewModel model)
    {
        model.CardGatewayConfigured = _cardGateway.IsConfigured;
        model.CardProviderName = _cardGateway.ProviderName;
    }
}
