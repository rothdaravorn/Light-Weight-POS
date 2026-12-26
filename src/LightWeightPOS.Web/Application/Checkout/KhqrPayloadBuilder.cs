using System.Globalization;
using System.Text;
using LightWeightPOS.Domain.Enums;

namespace LightWeightPOS.Application.Checkout;

public sealed record KhqrPayloadRequest(
    string BakongAccountId,
    string MerchantName,
    string MerchantCity,
    string MerchantCategoryCode,
    string? BillNumber,
    string? MobileNumber,
    string? StoreLabel,
    string? TerminalLabel,
    CurrencyCode Currency,
    decimal Amount,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ExpiresAt);

/// <summary>
/// Builds a dynamic KHQR payload (EMVCo merchant-presented QR profile with Bakong tag 29).
/// Every field is a tag-length-value (TLV) element followed by CRC-16/CCITT-FALSE in tag 63.
/// No network call is made: this only prepares the payload; payment confirmation is separate.
/// Reference: NBC Bakong KHQR content guideline and KHQR SDK documentation.
/// </summary>
public static class KhqrPayloadBuilder
{
    public static string BuildDynamic(KhqrPayloadRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var accountId = Field(request.BakongAccountId, 32);
        if (accountId.Length == 0)
        {
            throw new ArgumentException("A Bakong account ID is required for KHQR.", nameof(request));
        }

        var merchantName = Field(request.MerchantName, 25);
        if (merchantName.Length == 0)
        {
            throw new ArgumentException("A merchant name is required for KHQR.", nameof(request));
        }

        var city = Field(string.IsNullOrWhiteSpace(request.MerchantCity) ? "Phnom Penh" : request.MerchantCity, 15);
        var mcc = DigitsOnly(request.MerchantCategoryCode, 4, "5999");
        if (request.Amount <= 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(request), "A dynamic KHQR amount must be greater than zero.");
        }

        var currencyCode = request.Currency switch
        {
            CurrencyCode.Usd => "840",
            CurrencyCode.Khr => "116",
            _ => throw new ArgumentOutOfRangeException(nameof(request), "Unsupported KHQR currency.")
        };

        var payload = new StringBuilder(256);
        Append(payload, "00", "01");               // Payload format indicator, version 1
        Append(payload, "01", "12");               // Dynamic QR (single use, amount embedded)

        var merchantAccount = Tlv("00", accountId);
        Append(payload, "29", merchantAccount);    // Individual / solo merchant account
        Append(payload, "52", mcc);                // Merchant category code
        Append(payload, "53", currencyCode);       // Transaction currency
        Append(payload, "54", FormatAmount(request.Amount, request.Currency));
        Append(payload, "58", "KH");               // Country code
        Append(payload, "59", merchantName);
        Append(payload, "60", city);

        var additional = new StringBuilder();
        var billNumber = Field(request.BillNumber, 25);
        if (billNumber.Length > 0)
        {
            additional.Append(Tlv("01", billNumber));
        }

        var mobile = Field(request.MobileNumber, 25);
        if (mobile.Length > 0)
        {
            additional.Append(Tlv("02", mobile));
        }

        var storeLabel = Field(request.StoreLabel, 25);
        if (storeLabel.Length > 0)
        {
            additional.Append(Tlv("03", storeLabel));
        }

        var terminalLabel = Field(request.TerminalLabel, 25);
        if (terminalLabel.Length > 0)
        {
            additional.Append(Tlv("07", terminalLabel));
        }

        if (additional.Length > 0)
        {
            Append(payload, "62", additional.ToString());
        }

        // Bakong timestamp template: subtag 00 = creation time (ms), subtag 01 = optional expiry (ms).
        var createdMs = new DateTimeOffset(request.CreatedAt.UtcDateTime).ToUnixTimeMilliseconds();
        var timestamps = new StringBuilder(Tlv("00", createdMs.ToString("D13", CultureInfo.InvariantCulture)));
        if (request.ExpiresAt is { } expires)
        {
            var expiresMs = new DateTimeOffset(expires.UtcDateTime).ToUnixTimeMilliseconds();
            timestamps.Append(Tlv("01", expiresMs.ToString("D13", CultureInfo.InvariantCulture)));
        }

        Append(payload, "99", timestamps.ToString());

        payload.Append("6304"); // start of CRC TLV; the checksum is calculated over the payload + "6304"
        var crc = ComputeCrc16(Encoding.UTF8.GetBytes(payload.ToString()));
        payload.Append(crc.ToString("X4", CultureInfo.InvariantCulture));
        return payload.ToString();
    }

    /// <summary>CRC-16/CCITT-FALSE: poly 0x1021, init 0xFFFF, no reflection, no final XOR.</summary>
    public static ushort ComputeCrc16(ReadOnlySpan<byte> data)
    {
        ushort crc = 0xFFFF;
        foreach (var value in data)
        {
            crc ^= (ushort)(value << 8);
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 0x8000) != 0
                    ? (ushort)((crc << 1) ^ 0x1021)
                    : (ushort)(crc << 1);
            }
        }

        return crc;
    }

    private static string FormatAmount(decimal amount, CurrencyCode currency)
        => currency == CurrencyCode.Usd
            ? decimal.Round(amount, 2, MidpointRounding.AwayFromZero).ToString("0.00", CultureInfo.InvariantCulture)
            : decimal.Round(amount, 0, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture);

    private static string Tlv(string tag, string value) => $"{tag}{value.Length:00}{value}";

    private static void Append(StringBuilder target, string tag, string value) => target.Append(Tlv(tag, value));

    /// <summary>ASCII-only value, control characters removed, trimmed and clipped to the KHQR field limit.</summary>
    private static string Field(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(Math.Min(maxLength, value.Length));
        foreach (var ch in value.Trim())
        {
            if (ch is >= ' ' and <= '~')
            {
                builder.Append(ch);
            }
        }

        var cleaned = builder.ToString().Trim();
        return cleaned.Length <= maxLength ? cleaned : cleaned[..maxLength].TrimEnd();
    }

    private static string DigitsOnly(string? value, int length, string fallback)
    {
        var digits = new string((value ?? string.Empty).Where(char.IsAsciiDigit).ToArray());
        return digits.Length == length ? digits : fallback;
    }
}
