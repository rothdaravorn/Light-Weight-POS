using System.Globalization;
using System.Text.RegularExpressions;

namespace LightWeightPOS.Application.Settings;

/// <summary>
/// Renders configurable receipt numbers from a template.
/// Supported tokens: {PREFIX}, {DATE}, {DATE:format}, {SEQ}, {SEQ:format}.
/// Example: "{PREFIX}-{DATE}-{SEQ:00000}" -> "BM-20261230-00001".
/// </summary>
public static partial class ReceiptNumberFormatter
{
    public const string DefaultFormat = "{PREFIX}-{DATE}-{SEQ:000000}";
    public const int MaxFormatLength = 64;
    public const int MaxRenderedLength = 32;

    /// <summary>Formats a receipt number using the given template. Falls back to the default template on invalid input.</summary>
    public static string Format(string? format, string? prefix, DateTime localDate, long sequence)
    {
        var template = string.IsNullOrWhiteSpace(format) ? DefaultFormat : format.Trim();
        var normalizedPrefix = StoreSettingsDefaults.NormalizePrefix(prefix);

        string Render(Match match)
        {
            var token = match.Groups[1].Value;
            var tokenFormat = match.Groups[2].Success ? match.Groups[2].Value : null;

            return token switch
            {
                "PREFIX" => normalizedPrefix,
                "DATE" => SafeDateFormat(localDate, string.IsNullOrWhiteSpace(tokenFormat) ? "yyyyMMdd" : tokenFormat),
                "SEQ" => SafeSequenceFormat(sequence, tokenFormat),
                _ => match.Value
            };
        }

        return TokenRegex().Replace(template, Render);
    }

    /// <summary>Computes a sample receipt number for the settings form preview.</summary>
    public static string Preview(string? format, string? prefix, DateTime localDate, long sequence = 1)
        => Format(format, prefix, localDate, sequence);

    /// <summary>Validates a receipt number template, returning errors keyed by field name.</summary>
    public static Dictionary<string, string[]> Validate(string? format)
    {
        var errors = new Dictionary<string, string[]>();
        void Add(string message)
        {
            errors["ReceiptNumberFormat"] = [message];
        }

        var template = (format ?? string.Empty).Trim();
        if (template.Length == 0)
        {
            Add("Enter a receipt number format.");
            return errors;
        }

        if (template.Length > MaxFormatLength)
        {
            Add($"Receipt number format must be {MaxFormatLength} characters or fewer.");
            return errors;
        }

        if (!PrintableRegex().IsMatch(template))
        {
            Add("Use plain Latin letters, numbers, spaces and punctuation such as - _ . / #.");
            return errors;
        }

        var matches = TokenRegex().Matches(template);
        var hasSequence = false;
        var remainder = template;
        foreach (Match match in matches)
        {
            var token = match.Groups[1].Value;
            var tokenFormat = match.Groups[2].Success ? match.Groups[2].Value : null;
            remainder = remainder.Replace(match.Value, string.Empty, StringComparison.Ordinal);

            switch (token)
            {
                case "PREFIX":
                    if (tokenFormat is not null)
                    {
                        Add("{PREFIX} does not accept a format. Use {PREFIX} only.");
                        return errors;
                    }
                    break;

                case "DATE":
                    if (!string.IsNullOrWhiteSpace(tokenFormat) && !DateTokenRegex().IsMatch(tokenFormat))
                    {
                        Add("Date format may use y, M and d characters only (for example {DATE:yyyyMMdd} or {DATE:yyMMdd}).");
                        return errors;
                    }
                    break;

                case "SEQ":
                    hasSequence = true;
                    if (!string.IsNullOrWhiteSpace(tokenFormat) && !SequenceTokenRegex().IsMatch(tokenFormat))
                    {
                        Add("Sequence format may use 0 (zero placeholder) only, up to 12 digits (for example {SEQ:00000}).");
                        return errors;
                    }
                    break;
            }
        }

        if (!hasSequence)
        {
            Add("Include {SEQ} or a padded sequence such as {SEQ:00000} so every receipt number is unique.");
            return errors;
        }

        if (remainder.Contains('{') || remainder.Contains('}'))
        {
            Add("Unknown placeholder. Supported placeholders are {PREFIX}, {DATE} and {SEQ}.");
            return errors;
        }

        var sample = Format(template, "BM", new DateTime(2026, 12, 30), 1);
        if (sample.Length > MaxRenderedLength)
        {
            Add($"The rendered receipt number is too long ({sample.Length} characters). Keep it to {MaxRenderedLength} characters or fewer.");
        }

        return errors;
    }

    private static string SafeDateFormat(DateTime localDate, string tokenFormat)
    {
        try
        {
            return localDate.ToString(tokenFormat, CultureInfo.InvariantCulture);
        }
        catch (FormatException)
        {
            return localDate.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        }
    }

    private static string SafeSequenceFormat(long sequence, string? tokenFormat)
    {
        if (string.IsNullOrWhiteSpace(tokenFormat))
        {
            return sequence.ToString(CultureInfo.InvariantCulture);
        }

        try
        {
            return sequence.ToString(tokenFormat, CultureInfo.InvariantCulture);
        }
        catch (FormatException)
        {
            return sequence.ToString(CultureInfo.InvariantCulture);
        }
    }

    [GeneratedRegex(@"\{(PREFIX|DATE|SEQ)(?::([^}]*))?\}")]
    private static partial Regex TokenRegex();

    [GeneratedRegex(@"^[A-Za-z0-9 _./#{}:-]+$")]
    private static partial Regex PrintableRegex();

    [GeneratedRegex(@"^[yMd/_.-]+$")]
    private static partial Regex DateTokenRegex();

    [GeneratedRegex(@"^[0#]{1,12}$")]
    private static partial Regex SequenceTokenRegex();
}