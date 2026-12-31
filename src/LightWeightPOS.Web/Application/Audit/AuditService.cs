using System.Text.Json;
using LightWeightPOS.Application.Common;
using LightWeightPOS.Domain.Entities;
using LightWeightPOS.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LightWeightPOS.Application.Audit;

/// <summary>
/// Audit categories used for filtering and categorizing audit trail entries.
/// </summary>
public static class AuditCategories
{
    public const string Authentication = "Auth";
    public const string Settings = "Settings";
    public const string Users = "Users";
    public const string Products = "Products";
    public const string Inventory = "Inventory";
    public const string Sales = "Sales";
    public const string Branches = "Branches";
}

/// <summary>
/// Standard audit action names.
/// </summary>
public static class AuditActions
{
    // Authentication
    public const string LoginSucceeded = "LoginSucceeded";
    public const string LoginFailed = "LoginFailed";
    public const string LoginLockedOut = "LoginLockedOut";
    public const string LoginInvalidCaptcha = "LoginInvalidCaptcha";
    public const string LoginInactiveUser = "LoginInactiveUser";
    public const string Logout = "Logout";

    // Settings
    public const string SettingsUpdated = "SettingsUpdated";
    public const string ReceiptFormatChanged = "ReceiptFormatChanged";
    public const string SecurityPolicyChanged = "SecurityPolicyChanged";

    // Users
    public const string UserCreated = "UserCreated";
    public const string UserUpdated = "UserUpdated";
    public const string UserDeactivated = "UserDeactivated";
    public const string UserActivated = "UserActivated";
    public const string UserRoleChanged = "UserRoleChanged";
    public const string UserPasswordChanged = "UserPasswordChanged";
    public const string UserPasswordReset = "UserPasswordReset";
    public const string SelfPasswordChanged = "SelfPasswordChanged";

    // Products
    public const string ProductCreated = "ProductCreated";
    public const string ProductUpdated = "ProductUpdated";
    public const string ProductImageUploaded = "ProductImageUploaded";
    public const string ProductImageRemoved = "ProductImageRemoved";
    public const string ProductDeactivated = "ProductDeactivated";
    public const string ProductActivated = "ProductActivated";

    // Branches
    public const string BranchCreated = "BranchCreated";
    public const string BranchUpdated = "BranchUpdated";
    public const string BranchDeactivated = "BranchDeactivated";
    public const string BranchActivated = "BranchActivated";
}

/// <summary>
/// Actor information captured at the time of an audited action.
/// </summary>
public sealed record AuditActor(
    string? UserId,
    string? Name,
    string? Email,
    string? Role,
    string? IpAddress);

/// <summary>
/// Creates immutable audit trail entries for security-relevant actions:
/// settings changes, login/logout (success/failure), password changes, user management.
/// Entries are never updated or deleted after creation.
/// </summary>
public sealed class AuditService
{
    private readonly ApplicationDbContext _db;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AuditService> _logger;

    public AuditService(ApplicationDbContext db, TimeProvider timeProvider, ILogger<AuditService> logger)
    {
        _db = db;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <summary>
    /// Log an audited action. Never throws — audit logging must not break the primary operation.
    /// </summary>
    public async Task LogAsync(
        string category,
        string action,
        AuditActor? actor,
        string? targetType = null,
        string? targetId = null,
        string? targetName = null,
        string? details = null,
        string? oldValuesJson = null,
        string? newValuesJson = null,
        string outcome = "Success",
        string? failureReason = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var entry = new AuditLog
            {
                OccurredAtUtc = _timeProvider.GetUtcNow().UtcDateTime,
                Category = category,
                Action = action,
                ActorUserId = actor?.UserId,
                ActorName = actor?.Name ?? "System",
                ActorEmail = actor?.Email,
                ActorRole = actor?.Role,
                IpAddress = actor?.IpAddress,
                TargetType = targetType,
                TargetId = targetId,
                TargetName = targetName,
                Details = details,
                OldValuesJson = oldValuesJson,
                NewValuesJson = newValuesJson,
                Outcome = outcome,
                FailureReason = failureReason
            };

            _db.AuditLogs.Add(entry);
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            // Audit logging must never block the primary operation.
            _logger.LogError(ex, "Failed to write audit log entry: {Category}/{Action}", category, action);
        }
    }

    /// <summary>Convenience overload for settings changes with before/after values.</summary>
    public async Task LogSettingsChangeAsync(
        AuditActor actor,
        string action,
        object? oldValues,
        object? newValues,
        string? details = null,
        CancellationToken cancellationToken = default)
    {
        var oldJson = oldValues is null ? null : JsonSerializer.Serialize(oldValues);
        var newJson = newValues is null ? null : JsonSerializer.Serialize(newValues);
        await LogAsync(
            AuditCategories.Settings,
            action,
            actor,
            targetType: "StoreSettings",
            targetId: "1",
            details: details,
            oldValuesJson: oldJson,
            newValuesJson: newJson,
            cancellationToken: cancellationToken);
    }

    /// <summary>Convenience overload for authentication events.</summary>
    public async Task LogAuthEventAsync(
        string action,
        AuditActor? actor,
        string outcome,
        string? failureReason = null,
        string? details = null,
        CancellationToken cancellationToken = default)
    {
        await LogAsync(
            AuditCategories.Authentication,
            action,
            actor,
            targetType: "ApplicationUser",
            targetId: actor?.UserId,
            targetName: actor?.Name,
            details: details,
            outcome: outcome,
            failureReason: failureReason,
            cancellationToken: cancellationToken);
    }

    /// <summary>Convenience overload for user management actions.</summary>
    public async Task LogUserActionAsync(
        string action,
        AuditActor actor,
        string targetUserId,
        string targetName,
        string? details = null,
        string outcome = "Success",
        string? failureReason = null,
        CancellationToken cancellationToken = default)
    {
        await LogAsync(
            AuditCategories.Users,
            action,
            actor,
            targetType: "ApplicationUser",
            targetId: targetUserId,
            targetName: targetName,
            details: details,
            outcome: outcome,
            failureReason: failureReason,
            cancellationToken: cancellationToken);
    }

    /// <summary>
    /// Query audit logs with optional filters. Returns newest first.
    /// </summary>
    public async Task<PagedResult<AuditLog>> GetPagedAsync(
        int page = 1,
        int pageSize = 50,
        string? category = null,
        string? action = null,
        string? actorUserId = null,
        DateTime? fromUtc = null,
        DateTime? toUtc = null,
        CancellationToken cancellationToken = default)
    {
        var query = _db.AuditLogs.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(category))
        {
            query = query.Where(a => a.Category == category);
        }

        if (!string.IsNullOrWhiteSpace(action))
        {
            query = query.Where(a => a.Action == action);
        }

        if (!string.IsNullOrWhiteSpace(actorUserId))
        {
            query = query.Where(a => a.ActorUserId == actorUserId);
        }

        if (fromUtc.HasValue)
        {
            query = query.Where(a => a.OccurredAtUtc >= fromUtc.Value);
        }

        if (toUtc.HasValue)
        {
            query = query.Where(a => a.OccurredAtUtc <= toUtc.Value);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var totalPages = totalCount == 0 ? 1 : (int)Math.Ceiling(totalCount / (double)pageSize);
        page = Math.Clamp(page, 1, totalPages);

        var items = await query
            .OrderByDescending(a => a.OccurredAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<AuditLog>(items, page, pageSize, totalCount);
    }
}