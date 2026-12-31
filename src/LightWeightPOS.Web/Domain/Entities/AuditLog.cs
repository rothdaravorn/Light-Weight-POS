namespace LightWeightPOS.Domain.Entities;

/// <summary>
/// Audit trail entry for security-relevant actions.
/// Immutable after creation; retained indefinitely for compliance.
/// </summary>
public sealed class AuditLog
{
    public long Id { get; set; }

    /// <summary>UTC timestamp when the action occurred.</summary>
    public DateTime OccurredAtUtc { get; set; }

    /// <summary>Category of the audited action (e.g. "Settings", "Auth", "Users", "Products").</summary>
    public string Category { get; set; } = string.Empty;

    /// <summary>Specific action performed (e.g. "SettingsUpdated", "LoginSucceeded", "PasswordChanged", "UserDeactivated").</summary>
    public string Action { get; set; } = string.Empty;

    /// <summary>ID of the user who performed the action (Identity user Id).</summary>
    public string? ActorUserId { get; set; }

    /// <summary>Display name of the actor at the time of the action.</summary>
    public string? ActorName { get; set; }

    /// <summary>Email of the actor at the time of the action.</summary>
    public string? ActorEmail { get; set; }

    /// <summary>Role of the actor at the time of the action.</summary>
    public string? ActorRole { get; set; }

    /// <summary>IP address of the actor (if available).</summary>
    public string? IpAddress { get; set; }

    /// <summary>Target entity type affected (e.g. "StoreSettings", "ApplicationUser", "Product").</summary>
    public string? TargetType { get; set; }

    /// <summary>Target entity ID affected (if applicable).</summary>
    public string? TargetId { get; set; }

    /// <summary>Target display name (e.g. user full name, product name).</summary>
    public string? TargetName { get; set; }

    /// <summary>Description of what changed (for settings) or additional context.</summary>
    public string? Details { get; set; }

    /// <summary>JSON-serialized before/after values for settings changes (optional).</summary>
    public string? OldValuesJson { get; set; }
    public string? NewValuesJson { get; set; }

    /// <summary>Outcome: "Success" or "Failure".</summary>
    public string Outcome { get; set; } = "Success";

    /// <summary>Failure reason if Outcome is "Failure".</summary>
    public string? FailureReason { get; set; }
}