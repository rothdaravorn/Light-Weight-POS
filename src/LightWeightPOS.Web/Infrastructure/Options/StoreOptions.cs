namespace LightWeightPOS.Infrastructure.Options;

public sealed class StoreOptions
{
    public const string SectionName = "Store";

    /// <summary>IANA or Windows time-zone id used for business dates and report grouping.</summary>
    public string TimeZoneId { get; set; } = "Asia/Phnom_Penh";
}
