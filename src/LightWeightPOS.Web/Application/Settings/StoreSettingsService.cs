using System.Text.RegularExpressions;
using LightWeightPOS.Application.Common;
using LightWeightPOS.Domain.Entities;
using LightWeightPOS.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LightWeightPOS.Application.Settings;

public sealed partial class StoreSettingsService
{
    private readonly ApplicationDbContext _db;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<StoreSettingsService> _logger;

    public StoreSettingsService(ApplicationDbContext db, TimeProvider timeProvider, ILogger<StoreSettingsService> logger)
    {
        _db = db;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <summary>Returns the singleton settings row, creating defaults if it has not been seeded yet.</summary>
    public async Task<StoreSettings> GetAsync(CancellationToken cancellationToken = default)
    {
        var settings = await _db.StoreSettings.FirstOrDefaultAsync(s => s.Id == StoreSettings.SingletonId, cancellationToken);
        if (settings is not null)
        {
            return settings;
        }

        settings = StoreSettingsDefaults.CreateDefault(_timeProvider.GetUtcNow().UtcDateTime);
        _db.StoreSettings.Add(settings);
        await _db.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Store settings were missing and have been created with defaults.");
        return settings;
    }

    public async Task<OperationResult> UpdateAsync(StoreSettingsUpdate input, CancellationToken cancellationToken = default)
    {
        var errors = Validate(input);
        if (errors.Count > 0)
        {
            return OperationResult.Failure(errors);
        }

        var settings = await GetAsync(cancellationToken);

        settings.StoreName = input.StoreName.Trim();
        settings.Address = input.Address.Trim();
        settings.Phone = input.Phone.Trim();
        settings.ReceiptFooter = input.ReceiptFooter.Trim();
        settings.ReceiptPrefix = StoreSettingsDefaults.NormalizePrefix(input.ReceiptPrefix);
        settings.TaxRatePercent = Money.RoundPercent(input.TaxRatePercent);
        settings.ExchangeRateKhrPerUsd = Money.RoundRate(input.ExchangeRateKhrPerUsd);
        settings.MaxManualDiscountPercent = Money.RoundPercent(input.MaxManualDiscountPercent);

        settings.KhqrEnabled = input.KhqrEnabled;
        settings.KhqrBakongAccountId = input.KhqrBakongAccountId.Trim().ToLowerInvariant();
        settings.KhqrMerchantName = input.KhqrMerchantName.Trim();
        settings.KhqrMerchantCity = input.KhqrMerchantCity.Trim();
        settings.KhqrMobileNumber = input.KhqrMobileNumber.Trim();
        settings.KhqrStoreLabel = input.KhqrStoreLabel.Trim();
        settings.KhqrTerminalLabel = input.KhqrTerminalLabel.Trim();
        settings.KhqrMerchantCategoryCode = input.KhqrMerchantCategoryCode.Trim();
        settings.UpdatedAtUtc = _timeProvider.GetUtcNow().UtcDateTime;

        await _db.SaveChangesAsync(cancellationToken);
        return OperationResult.Success();
    }

    public static Dictionary<string, string[]> Validate(StoreSettingsUpdate input)
    {
        var errors = new Dictionary<string, string[]>();

        void Add(string key, string message)
        {
            if (!errors.TryGetValue(key, out var list))
            {
                list = [];
                errors[key] = list;
            }

            errors[key] = [.. list, message];
        }

        if (string.IsNullOrWhiteSpace(input.StoreName) || input.StoreName.Trim().Length > 100)
        {
            Add(nameof(input.StoreName), "Store name is required (maximum 100 characters).");
        }

        if (input.Address.Trim().Length > 200)
        {
            Add(nameof(input.Address), "Address must be 200 characters or fewer.");
        }

        if (input.Phone.Trim().Length > 30)
        {
            Add(nameof(input.Phone), "Phone must be 30 characters or fewer.");
        }

        if (input.ReceiptFooter.Trim().Length > 160)
        {
            Add(nameof(input.ReceiptFooter), "Receipt footer must be 160 characters or fewer.");
        }

        if (!PrefixRegex().IsMatch(input.ReceiptPrefix.Trim()))
        {
            Add(nameof(input.ReceiptPrefix), "Receipt prefix must be 2–4 letters.");
        }

        if (input.TaxRatePercent is < 0m or > 100m)
        {
            Add(nameof(input.TaxRatePercent), "Tax rate must be between 0 and 100.");
        }

        if (input.ExchangeRateKhrPerUsd is < 1m or > 100_000m)
        {
            Add(nameof(input.ExchangeRateKhrPerUsd), "Exchange rate must be between 1 and 100,000 KHR per USD.");
        }

        if (input.MaxManualDiscountPercent is < 0m or > 100m)
        {
            Add(nameof(input.MaxManualDiscountPercent), "Maximum discount must be between 0 and 100.");
        }

        if (input.KhqrEnabled || !string.IsNullOrWhiteSpace(input.KhqrBakongAccountId))
        {
            if (!BakongAccountRegex().IsMatch(input.KhqrBakongAccountId.Trim()))
            {
                Add(nameof(input.KhqrBakongAccountId), "Enter a Bakong account such as name@bank (6–32 characters).");
            }
        }

        if (string.IsNullOrWhiteSpace(input.KhqrMerchantName) || input.KhqrMerchantName.Trim().Length > 25)
        {
            Add(nameof(input.KhqrMerchantName), "Merchant name is required (maximum 25 characters).");
        }
        else if (!PrintableAsciiRegex().IsMatch(input.KhqrMerchantName.Trim()))
        {
            Add(nameof(input.KhqrMerchantName), "Use plain Latin letters, numbers and common punctuation for KHQR.");
        }

        if (string.IsNullOrWhiteSpace(input.KhqrMerchantCity) || input.KhqrMerchantCity.Trim().Length > 15)
        {
            Add(nameof(input.KhqrMerchantCity), "Merchant city is required (maximum 15 characters).");
        }
        else if (!PrintableAsciiRegex().IsMatch(input.KhqrMerchantCity.Trim()))
        {
            Add(nameof(input.KhqrMerchantCity), "Use plain Latin letters, numbers and common punctuation for KHQR.");
        }

        if (!PhoneRegex().IsMatch(input.KhqrMobileNumber.Trim()))
        {
            Add(nameof(input.KhqrMobileNumber), "Mobile number may contain digits, spaces and an optional leading + (maximum 25 characters).");
        }

        if (input.KhqrStoreLabel.Trim().Length > 25 || !PrintableAsciiRegex().IsMatch(input.KhqrStoreLabel.Trim()))
        {
            Add(nameof(input.KhqrStoreLabel), "Store label is required (maximum 25 plain characters).");
        }

        if (input.KhqrTerminalLabel.Trim().Length > 25 || !PrintableAsciiRegex().IsMatch(input.KhqrTerminalLabel.Trim()))
        {
            Add(nameof(input.KhqrTerminalLabel), "Terminal label is required (maximum 25 plain characters).");
        }

        if (!MccRegex().IsMatch(input.KhqrMerchantCategoryCode.Trim()))
        {
            Add(nameof(input.KhqrMerchantCategoryCode), "Merchant category code must be 4 digits.");
        }

        return errors;
    }

    [GeneratedRegex("^[A-Za-z]{2,4}$")]
    private static partial Regex PrefixRegex();

    [GeneratedRegex(@"^[a-z0-9._-]{3,32}@[a-z0-9]{2,20}$", RegexOptions.IgnoreCase)]
    private static partial Regex BakongAccountRegex();

    [GeneratedRegex(@"^[A-Za-z0-9 .,'&()_+#/-]+$")]
    private static partial Regex PrintableAsciiRegex();

    [GeneratedRegex(@"^[0-9+ ]{0,25}$")]
    private static partial Regex PhoneRegex();

    [GeneratedRegex(@"^[0-9]{4}$")]
    private static partial Regex MccRegex();
}
