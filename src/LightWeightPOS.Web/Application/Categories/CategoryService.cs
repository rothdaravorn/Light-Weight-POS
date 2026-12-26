using System.Text.RegularExpressions;
using LightWeightPOS.Application.Common;
using LightWeightPOS.Domain.Entities;
using LightWeightPOS.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace LightWeightPOS.Application.Categories;

public sealed record CategoryListItem(int Id, string Name, bool IsActive, int ProductCount, int ActiveProductCount);

public sealed record CategoryFormData(int Id, string Name, bool IsActive, int ProductCount);

public sealed class CategoryCommand
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public sealed record CategoryOption(int Id, string Name, bool IsActive);

public sealed partial class CategoryService
{
    private readonly ApplicationDbContext _db;
    private readonly TimeProvider _timeProvider;

    public CategoryService(ApplicationDbContext db, TimeProvider timeProvider)
    {
        _db = db;
        _timeProvider = timeProvider;
    }

    public async Task<IReadOnlyList<CategoryListItem>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        return await _db.Categories.AsNoTracking()
            .OrderByDescending(c => c.IsActive)
            .ThenBy(c => c.Name)
            .Select(c => new CategoryListItem(
                c.Id,
                c.Name,
                c.IsActive,
                c.Products.Count(),
                c.Products.Count(p => p.IsActive)))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<CategoryOption>> GetOptionsAsync(bool includeInactive = false, CancellationToken cancellationToken = default)
    {
        var query = _db.Categories.AsNoTracking().AsQueryable();
        if (!includeInactive)
        {
            query = query.Where(c => c.IsActive);
        }

        return await query.OrderBy(c => c.Name)
            .Select(c => new CategoryOption(c.Id, c.Name, c.IsActive))
            .ToListAsync(cancellationToken);
    }

    public async Task<CategoryFormData?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        return await _db.Categories.AsNoTracking()
            .Where(c => c.Id == id)
            .Select(c => new CategoryFormData(c.Id, c.Name, c.IsActive, c.Products.Count()))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<OperationResult<int>> CreateAsync(CategoryCommand command, CancellationToken cancellationToken = default)
    {
        var name = (command.Name ?? string.Empty).Trim();
        var error = await ValidateNameAsync(name, excludeId: null, cancellationToken);
        if (error is not null)
        {
            return OperationResult<int>.Failure("Name", error);
        }

        var category = new Category
        {
            Name = name,
            IsActive = true,
            CreatedAtUtc = _timeProvider.GetUtcNow().UtcDateTime
        };
        _db.Categories.Add(category);

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
            return OperationResult<int>.Success(category.Id);
        }
        catch (DbUpdateException)
        {
            _db.ChangeTracker.Clear();
            return OperationResult<int>.Failure("Name", "A category with that name already exists.");
        }
    }

    public async Task<OperationResult> UpdateAsync(CategoryCommand command, CancellationToken cancellationToken = default)
    {
        var name = (command.Name ?? string.Empty).Trim();
        var error = await ValidateNameAsync(name, command.Id, cancellationToken);
        if (error is not null)
        {
            return OperationResult.Failure("Name", error);
        }

        var category = await _db.Categories.FirstOrDefaultAsync(c => c.Id == command.Id, cancellationToken);
        if (category is null)
        {
            return OperationResult.Failure("Id", "Category not found.");
        }

        category.Name = name;
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
            return OperationResult.Success();
        }
        catch (DbUpdateException)
        {
            _db.ChangeTracker.Clear();
            return OperationResult.Failure("Name", "A category with that name already exists.");
        }
    }

    public async Task<OperationResult<bool>> ToggleActiveAsync(int id, CancellationToken cancellationToken = default)
    {
        var category = await _db.Categories.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (category is null)
        {
            return OperationResult<bool>.Failure("Id", "Category not found.");
        }

        if (category.IsActive)
        {
            var hasActiveProducts = await _db.Products.AnyAsync(p => p.CategoryId == id && p.IsActive, cancellationToken);
            if (hasActiveProducts)
            {
                return OperationResult<bool>.Failure("Id", "Move or deactivate this category's active products before deactivating the category.");
            }
        }

        category.IsActive = !category.IsActive;
        await _db.SaveChangesAsync(cancellationToken);
        return OperationResult<bool>.Success(category.IsActive);
    }

    private async Task<string?> ValidateNameAsync(string name, int? excludeId, CancellationToken cancellationToken)
    {
        if (name.Length is < 2 or > 80 || !NameRegex().IsMatch(name))
        {
            return "Category name must be 2–80 characters using letters, numbers, spaces and simple punctuation.";
        }

        var exists = await _db.Categories.AnyAsync(
            c => c.Name == name && (excludeId == null || c.Id != excludeId.Value),
            cancellationToken);
        return exists ? "A category with that name already exists." : null;
    }

    [GeneratedRegex(@"^[\p{L}\p{N} .,'&()/+-]+$")]
    private static partial Regex NameRegex();
}
