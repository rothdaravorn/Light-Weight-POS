using LightWeightPOS.Application.Common;

namespace LightWeightPOS.Tests;

public sealed class TimeZoneHelperTests
{
    [Fact]
    public void ToLocal_And_ToUtc_RoundTripCambodiaTime()
    {
        var zone = TimeZoneInfo.CreateCustomTimeZone("Test +7", TimeSpan.FromHours(7), "Test +7", "Test +7");

        var local = TimeZoneHelper.ToLocal(new DateTime(2026, 6, 15, 18, 30, 0, DateTimeKind.Utc), zone);
        Assert.Equal(new DateTime(2026, 6, 16, 1, 30, 0), local);

        var utc = TimeZoneHelper.ToUtc(new DateTime(2026, 6, 16, 0, 0, 0), zone);
        Assert.Equal(new DateTime(2026, 6, 15, 17, 0, 0, DateTimeKind.Utc), utc);
    }

    [Fact]
    public void LocalDateRange_UsesHalfOpenUtcBoundsForInclusiveLocalDates()
    {
        var zone = TimeZoneInfo.CreateCustomTimeZone("Test +7", TimeSpan.FromHours(7), "Test +7", "Test +7");

        var (start, end) = TimeZoneHelper.LocalDateRange(
            new DateTime(2026, 6, 15),
            new DateTime(2026, 6, 15),
            zone);

        Assert.Equal(new DateTime(2026, 6, 14, 17, 0, 0, DateTimeKind.Utc), start);
        Assert.Equal(new DateTime(2026, 6, 15, 17, 0, 0, DateTimeKind.Utc), end);
    }

    [Fact]
    public void Resolve_FallsBackToUtcForMissingOrUnknownIds()
    {
        Assert.Equal(TimeZoneInfo.Utc, TimeZoneHelper.Resolve(null));
        Assert.Equal(TimeZoneInfo.Utc, TimeZoneHelper.Resolve("Not/A_Real_Zone"));
        Assert.Equal(TimeZoneInfo.Utc, TimeZoneHelper.Resolve(""));
    }

    [Fact]
    public void IsValidTimeZone_AcceptsUtc_AndRejectsGarbage()
    {
        Assert.True(TimeZoneHelper.IsValidTimeZone("UTC"));
        Assert.False(TimeZoneHelper.IsValidTimeZone("Not/A_Real_Zone"));
        Assert.False(TimeZoneHelper.IsValidTimeZone("   "));
    }

    [Fact]
    public void IsValidTimeZone_ResolvesCambodiaIanaIdOnThisRuntime()
    {
        // The app defaults Store:TimeZoneId to Asia/Phnom_Penh and fails fast at startup if the
        // host cannot resolve it. .NET on Windows resolves IANA ids through ICU.
        Assert.True(TimeZoneHelper.IsValidTimeZone("Asia/Phnom_Penh"));
    }

    [Fact]
    public void FormatOffset_UsesUtcWhenZoneIsUtc()
    {
        Assert.Equal("UTC+00:00", TimeZoneHelper.FormatOffset(TimeZoneInfo.Utc));
    }
}
