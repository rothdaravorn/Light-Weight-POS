using Microsoft.AspNetCore.Identity;

namespace LightWeightPOS.Domain.Entities;

/// <summary>
/// Application user. Identity supplies credentials, lockout and security stamps;
/// the POS adds a display name and an account-level active flag.
/// </summary>
public sealed class ApplicationUser : IdentityUser
{
    public string FullName { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; }
}
