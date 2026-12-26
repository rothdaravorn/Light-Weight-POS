using System.Globalization;

namespace LightWeightPOS.Application.Common;

/// <summary>
/// Business dates are interpreted in the configured store time zone and stored in UTC.
/// Keeping conversion in one place prevents off-by-one-day errors in reports.
/// </summary>
public static class TimeZoneHelper
{
    public static readonly string[] CommonFormats = ["dd MMM yyyy, HH:mm", "dd MMM yyyy"];

    public static TimeZoneInfo Resolve(string? timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId))
        {
            return TimeZoneInfo.Utc;
        }

        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId.Trim());
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.Utc;
        }
        catch (InvalidTimeZoneException)
        {
            return TimeZoneInfo.Utc;
        }
    }

    public static bool IsValidTimeZone(string? timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId))
        {
            return false;
        }

        try
        {
            _ = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId.Trim());
            return true;
        }
        catch (TimeZoneNotFoundException)
        {
            return false;
        }
        catch (InvalidTimeZoneException)
        {
            return false;
        }
    }

    /// <summary>Converts a UTC instant into the store's local wall-clock time.</summary>
    public static DateTime ToLocal(DateTime utc, TimeZoneInfo timeZone)
    {
        var utcKind = DateTime.SpecifyKind(utc, DateTimeKind.Utc);
        return TimeZoneInfo.ConvertTimeFromUtc(utcKind, timeZone);
    }

    /// <summary>Treats an unspecified DateTime as local store wall-clock time and converts it to UTC.</summary>
    public static DateTime ToUtc(DateTime local, TimeZoneInfo timeZone)
    {
        if (local.Kind == DateTimeKind.Utc)
        {
            return local;
        }

        var unspecified = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(unspecified, timeZone);
    }

    public static DateTime LocalToday(DateTime utcNow, TimeZoneInfo timeZone)
        => ToLocal(utcNow, timeZone).Date;

    /// <summary>Half-open UTC bounds [start, end) covering the inclusive local date range.</summary>
    public static (DateTime StartUtc, DateTime EndUtc) LocalDateRange(
        DateTime fromLocalDate,
        DateTime toLocalInclusiveDate,
        TimeZoneInfo timeZone)
    {
        var startLocal = DateTime.SpecifyKind(fromLocalDate.Date, DateTimeKind.Unspecified);
        var endLocalExclusive = DateTime.SpecifyKind(toLocalInclusiveDate.Date.AddDays(1), DateTimeKind.Unspecified);

        return (
            TimeZoneInfo.ConvertTimeToUtc(startLocal, timeZone),
            TimeZoneInfo.ConvertTimeToUtc(endLocalExclusive, timeZone));
    }

    public static string FormatLocal(DateTime utc, TimeZoneInfo timeZone, string format)
        => ToLocal(utc, timeZone).ToString(format, CultureInfo.InvariantCulture);

    public static string FormatOffset(TimeZoneInfo timeZone)
    {
        var offset = timeZone.GetUtcOffset(DateTime.UtcNow);
        var sign = offset < TimeSpan.Zero ? "-" : "+";
        return $"UTC{sign}{offset:hh\\:mm}";
    }
}
