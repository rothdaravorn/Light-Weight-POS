using System.Globalization;
using System.Text.RegularExpressions;
using LightWeightPOS.Application.Audit;
using LightWeightPOS.Application.Common;
using LightWeightPOS.Application.Security;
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
    private readonly AuditService? _audit;
    private readonly SecurityPolicyStore? _policy;

    public StoreSettingsService(
        ApplicationDbContext db,
        TimeProvider timeProvider,
        ILogger<StoreSettingsService> logger,
        AuditService? audit = null,
        SecurityPolicyStore? policy = null)
    {
        _db = db;
        _timeProvider = timeProvider;
        _logger = logger;
        _audit = audit;
        _policy = policy;
    }

    /// <summary>Returns the singleton settings row, creating defaults if it has not been seeded yet.</summary>
    public async Task<StoreSettings> GetAsync(CancellationToken cancellationToken = default)
    {
        var settings = await _db.StoreSettings.FirstOrDefaultAsync(s => s.Id == StoreSettings.SingletonId, cancellationToken);
        if (settings is not null)
        {
            _policy?.Update(settings);
            return settings;
        }

        settings = StoreSettingsDefaults.CreateDefault(_timeProvider.GetUtcNow().UtcDateTime);
        _db.StoreSettings.Add(settings);
        await _db.SaveChangesAsync(cancellationToken);
        _policy?.Update(settings);
        _logger.LogInformation("Store settings were missing and have been created with defaults.");
        return settings;
    }

    public Task<OperationResult> UpdateAsync(StoreSettingsUpdate input, CancellationToken cancellationToken = default)
        => UpdateAsync(input, actor: null, cancellationToken);

    public async Task<OperationResult> UpdateAsync(StoreSettingsUpdate input, AuditActor? actor, CancellationToken cancellationToken = default)
    {
        var errors = Validate(input);
        if (errors.Count > 0)
        {
            return OperationResult.Failure(errors);
        }

        var settings = await GetAsync(cancellationToken);

        // Snapshot for audit.
        var oldValues = Snapshot(settings);

        settings.StoreName = input.StoreName.Trim();
        settings.Address = input.Address.Trim();
        settings.Phone = input.Phone.Trim();
        settings.ReceiptFooter = input.ReceiptFooter.Trim();
        settings.ReceiptPrefix = StoreSettingsDefaults.NormalizePrefix(input.ReceiptPrefix);
        settings.ReceiptNumberFormat = StoreSettingsDefaults.NormalizeReceiptFormat(input.ReceiptNumberFormat);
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

        settings.PasswordMinLength = input.PasswordMinLength;
        settings.PasswordRequireUppercase = input.PasswordRequireUppercase;
        settings.PasswordRequireLowercase = input.PasswordRequireLowercase;
        settings.PasswordRequireDigit = input.PasswordRequireDigit;
        settings.PasswordRequireNonAlphanumeric = input.PasswordRequireNonAlphanumeric;
        settings.MaxFailedLoginAttempts = input.MaxFailedLoginAttempts;
        settings.LockoutMinutes = input.LockoutMinutes;

        settings.UpdatedAtUtc = _timeProvider.GetUtcNow().UtcDateTime;

        await _db.SaveChangesAsync(cancellationToken);
        _policy?.Update(settings);

        if (_audit is not null && actor is not null)
        {
            await LogSettingsAuditAsync(oldValues, Snapshot(settings), actor, cancellationToken);
        }

        return OperationResult.Success();
    }

    private async Task LogSettingsAuditAsync(
        Dictionary<string, string> oldValues,
        Dictionary<string, string> newValues,
        AuditActor actor,
        CancellationToken cancellationToken)
    {
        foreach (var (key, oldValue) in oldValues)
        {
            var newValue = newValues.GetValueOrDefault(key, string.Empty);
            if (string.Equals(oldValue, newValue, StringComparison.Ordinal))
            {
                continue;
            }

            var action = key == nameof(StoreSettings.ReceiptNumberFormat)
                ? AuditActions.ReceiptFormatChanged
                : key.StartsWith("Password", StringComparison.Ordinal)
                    || key is nameof(StoreSettings.MaxFailedLoginAttempts) or nameof(StoreSettings.LockoutMinutes)
                    ? AuditActions.SecurityPolicyChanged
                    : AuditActions.SettingsUpdated;

            await _audit!.LogAsync(
                AuditCategories.Settings,
                action,
                actor,
                targetType: nameof(StoreSettings),
                targetId: StoreSettings.SingletonId.ToString(CultureInfo.InvariantCulture),
                targetName: "Store settings",
                details: $"{key}: {oldValue} → {newValue}",
                oldValuesJson: System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, string> { [key] = oldValue }),
                newValuesJson: System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, string> { [key] = newValue }),
                cancellationToken: cancellationToken);
        }
    }

    private static Dictionary<string, string> Snapshot(StoreSettings settings) => new()
    {
        [nameof(StoreSettings.StoreName)] = settings.StoreName,
        [nameof(StoreSettings.Address)] = settings.Address,
        [nameof(StoreSettings.Phone)] = settings.Phone,
        [nameof(StoreSettings.ReceiptFooter)] = settings.ReceiptFooter,
        [nameof(StoreSettings.ReceiptPrefix)] = settings.ReceiptPrefix,
        [nameof(StoreSettings.ReceiptNumberFormat)] = settings.ReceiptNumberFormat,
        [nameof(StoreSettings.TaxRatePercent)] = settings.TaxRatePercent.ToString(CultureInfo.InvariantCulture),
        [nameof(StoreSettings.ExchangeRateKhrPerUsd)] = settings.ExchangeRateKhrPerUsd.ToString(CultureInfo.InvariantCulture),
        [nameof(StoreSettings.MaxManualDiscountPercent)] = settings.MaxManualDiscountPercent.ToString(CultureInfo.InvariantCulture),
        [nameof(StoreSettings.KhqrEnabled)] = settings.KhqrEnabled.ToString(),
        [nameof(StoreSettings.KhqrBakongAccountId)] = settings.KhqrBakongAccountId,
        [nameof(StoreSettings.KhqrMerchantName)] = settings.KhqrMerchantName,
        [nameof(StoreSettings.KhqrMerchantCity)] = settings.KhqrMerchantCity,
        [nameof(StoreSettings.KhqrMobileNumber)] = settings.KhqrMobileNumber,
        [nameof(StoreSettings.KhqrStoreLabel)] = settings.KhqrStoreLabel,
        [nameof(StoreSettings.KhqrTerminalLabel)] = settings.KhqrTerminalLabel,
        [nameof(StoreSettings.KhqrMerchantCategoryCode)] = settings.KhqrMerchantCategoryCode,
        [nameof(StoreSettings.PasswordMinLength)] = settings.PasswordMinLength.ToString(CultureInfo.InvariantCulture),
        [nameof(StoreSettings.PasswordRequireUppercase)] = settings.PasswordRequireUppercase.ToString(),
        [nameof(StoreSettings.PasswordRequireLowercase)] = settings.PasswordRequireLowercase.ToString(),
        [nameof(StoreSettings.PasswordRequireDigit)] = settings.PasswordRequireDigit.ToString(),
        [nameof(StoreSettings.PasswordRequireNonAlphanumeric)] = settings.PasswordRequireNonAlphanumeric.ToString(),
        [nameof(StoreSettings.MaxFailedLoginAttempts)] = settings.MaxFailedLoginAttempts.ToString(CultureInfo.InvariantCulture),
        [nameof(StoreSettings.LockoutMinutes)] = settings.LockoutMinutes.ToString(CultureInfo.InvariantCulture)
    };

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

        foreach (var (key, messages) in ReceiptNumberFormatter.Validate(input.ReceiptNumberFormat))
        {
            foreach (var message in messages)
            {
                Add(key, message);
            }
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

        // Password security policy.
        if (input.PasswordMinLength is < 6 or > 128)
        {
            Add(nameof(input.PasswordMinLength), "Minimum password length must be between 6 and 128 characters.");
        }

        if (input.MaxFailedLoginAttempts is < 1 or > 50)
        {
            Add(nameof(input.MaxFailedLoginAttempts), "Maximum failed login attempts must be between 1 and 50.");
        }

        if (input.LockoutMinutes is < 1 or > 1440)
        {
            Add(nameof(input.LockoutMinutes), "Lockout duration must be between 1 and 1440 minutes (24 hours).");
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