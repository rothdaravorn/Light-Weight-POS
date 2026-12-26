namespace LightWeightPOS.Infrastructure.Options;

/// <summary>
/// Development seed settings. Emails live in appsettings.Development.json;
/// passwords must come from user-secrets or environment variables (never source control).
/// </summary>
public sealed class SeedOptions
{
    public const string SectionName = "Seed";

    public bool Enabled { get; set; }
    public bool IncludeSampleSales { get; set; } = true;

    public string AdminFullName { get; set; } = "Borey Mart Administrator";
    public string AdminEmail { get; set; } = string.Empty;
    public string AdminPassword { get; set; } = string.Empty;

    public string ManagerFullName { get; set; } = "Dara Sok";
    public string ManagerEmail { get; set; } = string.Empty;
    public string ManagerPassword { get; set; } = string.Empty;

    public string CashierFullName { get; set; } = "Sophea Chan";
    public string CashierEmail { get; set; } = string.Empty;
    public string CashierPassword { get; set; } = string.Empty;
}
