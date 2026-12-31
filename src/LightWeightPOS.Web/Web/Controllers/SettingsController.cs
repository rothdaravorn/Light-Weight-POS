using LightWeightPOS.Web.Helpers;
using LightWeightPOS.Application.Audit;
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
    private readonly StoreLogoService _logo;
    private readonly AuditService _audit;
    private readonly ICardPaymentGateway _cardGateway;

    public SettingsController(StoreSettingsService settings, StoreLogoService logo, AuditService audit, ICardPaymentGateway cardGateway)
    {
        _settings = settings;
        _logo = logo;
        _audit = audit;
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
            ReceiptNumberFormat = model.ReceiptNumberFormat,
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
            KhqrMerchantCategoryCode = model.KhqrMerchantCategoryCode,
            PasswordMinLength = model.PasswordMinLength,
            PasswordRequireUppercase = model.PasswordRequireUppercase,
            PasswordRequireLowercase = model.PasswordRequireLowercase,
            PasswordRequireDigit = model.PasswordRequireDigit,
            PasswordRequireNonAlphanumeric = model.PasswordRequireNonAlphanumeric,
            MaxFailedLoginAttempts = model.MaxFailedLoginAttempts,
            LockoutMinutes = model.LockoutMinutes
        }, BuildActor(), cancellationToken);

        if (!result.Succeeded)
        {
            AddErrors(result);
            PopulateIntegrationStatus(model);
            return View(model);
        }

        if (model.LogoFile is not null && model.LogoFile.Length > 0)
        {
            var upload = await _logo.UploadAsync(model.LogoFile, cancellationToken);
            if (!upload.Succeeded)
            {
                FlashError("Store settings were saved, but the logo was not uploaded: "
                    + string.Join(" ", upload.Errors.Values.SelectMany(v => v)));
                return RedirectToAction(nameof(Index));
            }

            await LogLogoAuditAsync("Store logo uploaded.", cancellationToken);
        }

        FlashSuccess("Store settings saved. New sales use the updated tax, exchange rate and KHQR details.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveLogo(CancellationToken cancellationToken)
    {
        var result = await _logo.RemoveAsync(cancellationToken);
        if (!result.Succeeded)
        {
            AddErrors(result);
        }
        else
        {
            await LogLogoAuditAsync("Store logo removed.", cancellationToken);
            FlashSuccess("Store logo removed.");
        }

        return RedirectToAction(nameof(Index));
    }

    private async Task LogLogoAuditAsync(string details, CancellationToken cancellationToken)
    {
        await _audit.LogAsync(
            AuditCategories.Settings,
            AuditActions.SettingsUpdated,
            BuildActor(),
            targetType: "StoreSettings",
            targetId: LightWeightPOS.Domain.Entities.StoreSettings.SingletonId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            targetName: "Store settings",
            details: details,
            cancellationToken: cancellationToken);
    }

    private AuditActor BuildActor() => new(
        User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value,
        User.Identity?.Name,
        User.Identity?.Name,
        User.IsInRole(Roles.Administrator) ? Roles.Administrator : User.IsInRole(Roles.Manager) ? Roles.Manager : Roles.Cashier,
        HttpContext.Connection.RemoteIpAddress?.ToString());

    private SettingsViewModel ToViewModel(LightWeightPOS.Domain.Entities.StoreSettings settings)
    {
        var model = new SettingsViewModel
        {
            StoreName = settings.StoreName,
            Address = settings.Address,
            Phone = settings.Phone,
            ReceiptFooter = settings.ReceiptFooter,
            ReceiptPrefix = settings.ReceiptPrefix,
            ReceiptNumberFormat = settings.ReceiptNumberFormat,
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
            KhqrMerchantCategoryCode = settings.KhqrMerchantCategoryCode,
            PasswordMinLength = settings.PasswordMinLength,
            PasswordRequireUppercase = settings.PasswordRequireUppercase,
            PasswordRequireLowercase = settings.PasswordRequireLowercase,
            PasswordRequireDigit = settings.PasswordRequireDigit,
            PasswordRequireNonAlphanumeric = settings.PasswordRequireNonAlphanumeric,
            MaxFailedLoginAttempts = settings.MaxFailedLoginAttempts,
            LockoutMinutes = settings.LockoutMinutes,
            LogoPath = settings.LogoPath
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
