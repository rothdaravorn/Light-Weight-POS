using LightWeightPOS.Application.Audit;
using LightWeightPOS.Application.Common;
using LightWeightPOS.Domain.Entities;
using LightWeightPOS.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LightWeightPOS.Application.Branches;

public sealed record BranchDto(long Id, string Name, string? Description, string? Address, bool IsActive, DateTime CreatedAtUtc, DateTime? UpdatedAtUtc);

public sealed record BranchOption(long Id, string Name, bool IsActive);

public sealed class BranchService
{
    private readonly ApplicationDbContext _db;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<BranchService> _logger;
    private readonly AuditService? _audit;

    public BranchService(ApplicationDbContext db, TimeProvider timeProvider, ILogger<BranchService> logger, AuditService? audit = null)
    {
        _db = db;
        _timeProvider = timeProvider;
        _logger = logger;
        _audit = audit;
    }

    public async Task<IReadOnlyList<BranchDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        return await _db.Branches
            .AsNoTracking()
            .OrderByDescending(b => b.IsActive)
            .ThenBy(b => b.Name)
            .Select(b => new BranchDto(b.Id, b.Name, b.Description, b.Address, b.IsActive, b.CreatedAtUtc, b.UpdatedAtUtc))
            .ToListAsync(cancellationToken);
    }

    /// <summary>Lightweight branch list for forms, filters and checkout selectors.</summary>
    public async Task<IReadOnlyList<BranchOption>> GetOptionsAsync(bool activeOnly = false, CancellationToken cancellationToken = default)
    {
        var query = _db.Branches.AsNoTracking();
        if (activeOnly)
        {
            query = query.Where(b => b.IsActive);
        }

        return await query
            .OrderByDescending(b => b.IsActive)
            .ThenBy(b => b.Name)
            .Select(b => new BranchOption(b.Id, b.Name, b.IsActive))
            .ToListAsync(cancellationToken);
    }

    public async Task<string?> GetNameAsync(long branchId, CancellationToken cancellationToken = default)
        => await _db.Branches.AsNoTracking()
            .Where(b => b.Id == branchId)
            .Select(b => b.Name)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<OperationResult<long>> CreateAsync(string name, string? description, string? address, AuditActor? actor = null, CancellationToken cancellationToken = default)
    {
        var errors = Validate(name, description, address);
        if (errors.Count > 0)
        {
            return OperationResult<long>.Failure(errors);
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var branch = new Branch
        {
            Name = name.Trim(),
            Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
            Address = string.IsNullOrWhiteSpace(address) ? null : address.Trim(),
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        _db.Branches.Add(branch);
        await _db.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Branch {Name} created.", branch.Name);

        if (_audit is not null)
        {
            await _audit.LogAsync(
                AuditCategories.Branches,
                AuditActions.BranchCreated,
                actor,
                targetType: nameof(Branch),
                targetId: branch.Id.ToString(),
                targetName: branch.Name,
                details: $"Branch \"{branch.Name}\" created.",
                cancellationToken: cancellationToken);
        }

        return OperationResult<long>.Success(branch.Id);
    }

    public async Task<OperationResult> UpdateAsync(long id, string name, string? description, string? address, AuditActor? actor = null, CancellationToken cancellationToken = default)
    {
        var errors = Validate(name, description, address);
        if (errors.Count > 0)
        {
            return OperationResult.Failure(errors);
        }

        var branch = await _db.Branches.FirstOrDefaultAsync(b => b.Id == id, cancellationToken);
        if (branch is null)
        {
            return OperationResult.Failure("Id", "Branch not found.");
        }

        var oldName = branch.Name;
        branch.Name = name.Trim();
        branch.Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        branch.Address = string.IsNullOrWhiteSpace(address) ? null : address.Trim();
        branch.UpdatedAtUtc = _timeProvider.GetUtcNow().UtcDateTime;
        await _db.SaveChangesAsync(cancellationToken);

        if (_audit is not null)
        {
            await _audit.LogAsync(
                AuditCategories.Branches,
                AuditActions.BranchUpdated,
                actor,
                targetType: nameof(Branch),
                targetId: branch.Id.ToString(),
                targetName: branch.Name,
                details: $"Branch updated (was \"{oldName}\").",
                cancellationToken: cancellationToken);
        }

        return OperationResult.Success();
    }

    public async Task<OperationResult<bool>> ToggleActiveAsync(long id, AuditActor? actor = null, CancellationToken cancellationToken = default)
    {
        var branch = await _db.Branches.FirstOrDefaultAsync(b => b.Id == id, cancellationToken);
        if (branch is null)
        {
            return OperationResult<bool>.Failure("Id", "Branch not found.");
        }

        branch.IsActive = !branch.IsActive;
        branch.UpdatedAtUtc = _timeProvider.GetUtcNow().UtcDateTime;
        await _db.SaveChangesAsync(cancellationToken);

        if (_audit is not null)
        {
            await _audit.LogAsync(
                AuditCategories.Branches,
                branch.IsActive ? AuditActions.BranchActivated : AuditActions.BranchDeactivated,
                actor,
                targetType: nameof(Branch),
                targetId: branch.Id.ToString(),
                targetName: branch.Name,
                details: $"Branch \"{branch.Name}\" {(branch.IsActive ? "reactivated" : "deactivated")}.",
                cancellationToken: cancellationToken);
        }

        return OperationResult<bool>.Success(branch.IsActive);
    }

    private static Dictionary<string, string[]> Validate(string name, string? description, string? address)
    {
        var errors = new Dictionary<string, string[]>();
        void Add(string key, string message) => errors[key] = [message];

        var trimmed = (name ?? string.Empty).Trim();
        if (trimmed.Length is < 2 or > 100)
        {
            Add("Name", "Branch name is required (2–100 characters).");
        }

        if ((description ?? string.Empty).Trim().Length > 255)
        {
            Add("Description", "Description must be 255 characters or fewer.");
        }

        if ((address ?? string.Empty).Trim().Length > 255)
        {
            Add("Address", "Address must be 255 characters or fewer.");
        }

        return errors;
    }
}