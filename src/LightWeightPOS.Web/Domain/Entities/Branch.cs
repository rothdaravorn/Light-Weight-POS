namespace LightWeightPOS.Domain.Entities;

/// <summary>
/// Represents a physical or logical branch of the company managed in Light Weight POS.
/// Branches share company-wide settings and add location management for multi-site businesses.
/// </summary>
public sealed class Branch
{
    public long Id { get; set; }

    /// <summary>Branch name (e.g. "Main Mall", "Central Market", "North Branch").</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Optional description of the branch location.</summary>
    public string? Description { get; set; }

    /// <summary>Store location address (optional).</summary>
    public string? Address { get; set; }

    /// <summary>Is this branch active in the system?</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>UTC timestamp when this branch was created.</summary>
    public DateTime CreatedAtUtc { get; set; }

    /// <summary>UTC timestamp when this branch was last modified.</summary>
    public DateTime? UpdatedAtUtc { get; set; }
}