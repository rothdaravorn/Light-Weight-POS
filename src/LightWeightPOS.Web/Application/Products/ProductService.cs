using LightWeightPOS.Application.Common;
using LightWeightPOS.Application.Checkout;
using LightWeightPOS.Application.Inventory;
using LightWeightPOS.Application.Settings;
using LightWeightPOS.Domain.Entities;
using LightWeightPOS.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace LightWeightPOS.Application.Products;

public sealed class ProductFilter
{
    public string? Search { get; set; }
    public int? CategoryId { get; set; }
    public long? BranchId { get; set; }
    public bool? IsActive { get; set; }
    public bool LowStockOnly { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 12;
}

public sealed record ProductListItem(
    int Id,
    string Name,
    string Sku,
    string Barcode,
    string CategoryName,
    decimal UnitPriceKhr,
    decimal UnitPriceUsd,
    bool IsTaxable,
    int StockQuantity,
    int ReorderThreshold,
    bool IsActive,
    bool CategoryIsActive,
    string? ImagePath,
    long? BranchId,
    string? BranchName);

public sealed record ProductEditData(
    int Id,
    string Name,
    string Sku,
    string Barcode,
    int CategoryId,
    string CategoryName,
    bool CategoryIsActive,
    decimal UnitPriceKhr,
    decimal UnitPriceUsd,
    decimal CostPriceKhr,
    decimal CostPriceUsd,
    bool IsTaxable,
    int StockQuantity,
    int ReorderThreshold,
    bool IsActive,
    string? ImagePath,
    long? BranchId,
    string? BranchName);

public sealed class ProductCommand
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Sku { get; set; } = string.Empty;
    public string Barcode { get; set; } = string.Empty;
    public int CategoryId { get; set; }
    public long? BranchId { get; set; }
    public decimal UnitPriceKhr { get; set; }
    public decimal CostPriceKhr { get; set; }
    public bool IsTaxable { get; set; } = true;
    public int StockQuantity { get; set; }
    public int ReorderThreshold { get; set; }
}

public sealed partial class ProductService
{
    private const decimal MaxMoneyKhr = 1_000_000_000m;
    private const int MaxStock = 1_000_000;

    private readonly ApplicationDbContext _db;
    private readonly ITransactionCoordinator _transactions;
    private readonly StoreSettingsService _settings;
    private readonly TimeProvider _timeProvider;

    public ProductService(
        ApplicationDbContext db,
        ITransactionCoordinator transactions,
        StoreSettingsService settings,
        TimeProvider timeProvider)
    {
        _db = db;
        _transactions = transactions;
        _settings = settings;
        _timeProvider = timeProvider;
    }

    public async Task<PagedResult<ProductListItem>> GetPagedAsync(ProductFilter filter, CancellationToken cancellationToken = default)
    {
        var exchangeRate = (await _settings.GetAsync(cancellationToken)).ExchangeRateKhrPerUsd;
        var query = _db.Products.AsNoTracking().Include(p => p.Category).AsQueryable();

        var term = (filter.Search ?? string.Empty).Trim();
        if (term.Length > 0)
        {
            if (term.Length > 80)
            {
                term = term[..80];
            }

            query = query.Where(p => p.Name.Contains(term) || p.Sku.Contains(term) || p.Barcode.Contains(term));
        }

        if (filter.CategoryId is > 0)
        {
            query = query.Where(p => p.CategoryId == filter.CategoryId.Value);
        }

        if (filter.BranchId is > 0)
        {
            // Shared products (no branch) are stocked by every branch.
            query = query.Where(p => p.BranchId == filter.BranchId.Value || p.BranchId == null);
        }

        if (filter.IsActive is { } active)
        {
            query = query.Where(p => p.IsActive == active);
        }

        if (filter.LowStockOnly)
        {
            query = query.Where(p => p.IsActive && p.StockQuantity <= p.ReorderThreshold);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var pageSize = Math.Clamp(filter.PageSize, 1, 50);
        var totalPages = totalCount == 0 ? 1 : (int)Math.Ceiling(totalCount / (double)pageSize);
        var page = Math.Clamp(filter.Page, 1, totalPages);

        var rows = await query
            .OrderByDescending(p => p.IsActive)
            .ThenBy(p => p.Name)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(p => new
            {
                p.Id,
                p.Name,
                p.Sku,
                p.Barcode,
                CategoryName = p.Category.Name,
                CategoryIsActive = p.Category.IsActive,
                p.UnitPrice,
                p.IsTaxable,
                p.StockQuantity,
                p.ReorderThreshold,
                p.IsActive,
                p.ImagePath,
                p.BranchId,
                BranchName = p.Branch != null ? p.Branch.Name : null
            })
            .ToListAsync(cancellationToken);

        var items = rows.Select(p => new ProductListItem(
            p.Id,
            p.Name,
            p.Sku,
            p.Barcode,
            p.CategoryName,
            p.UnitPrice,
            Money.ToUsd(p.UnitPrice, exchangeRate),
            p.IsTaxable,
            p.StockQuantity,
            p.ReorderThreshold,
            p.IsActive,
            p.CategoryIsActive,
            p.ImagePath,
            p.BranchId,
            p.BranchName)).ToList();

        return new PagedResult<ProductListItem>(items, page, pageSize, totalCount);
    }

    public async Task<ProductEditData?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        var exchangeRate = (await _settings.GetAsync(cancellationToken)).ExchangeRateKhrPerUsd;
        return await _db.Products.AsNoTracking()
            .Where(p => p.Id == id)
            .Select(p => new ProductEditData(
                p.Id,
                p.Name,
                p.Sku,
                p.Barcode,
                p.CategoryId,
                p.Category.Name,
                p.Category.IsActive,
                p.UnitPrice,
                Money.ToUsd(p.UnitPrice, exchangeRate),
                p.CostPrice,
                Money.ToUsd(p.CostPrice, exchangeRate),
                p.IsTaxable,
                p.StockQuantity,
                p.ReorderThreshold,
                p.IsActive,
                p.ImagePath,
                p.BranchId,
                p.Branch != null ? p.Branch.Name : null))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<OperationResult<int>> CreateAsync(ProductCommand command, string userId, CancellationToken cancellationToken = default)
    {
        var errors = await ValidateAsync(command, productId: null, cancellationToken);
        if (errors.Count > 0)
        {
            return OperationResult<int>.Failure(errors);
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;

        try
        {
            return await _transactions.ExecuteAsync(async () =>
            {
                var product = new Product
                {
                    Name = command.Name.Trim(),
                    Sku = NormalizeCode(command.Sku),
                    Barcode = NormalizeCode(command.Barcode),
                    CategoryId = command.CategoryId,
                    BranchId = command.BranchId is > 0 ? command.BranchId : null,
                    UnitPrice = Money.RoundKhr(command.UnitPriceKhr),
                    CostPrice = Money.RoundKhr(command.CostPriceKhr),
                    IsTaxable = command.IsTaxable,
                    StockQuantity = command.StockQuantity,
                    ReorderThreshold = command.ReorderThreshold,
                    IsActive = true,
                    CreatedAtUtc = now
                };

                _db.Products.Add(product);

                if (command.StockQuantity > 0)
                {
                    // Opening stock is an audited movement, not a silent column update.
                    _db.StockAdjustments.Add(new StockAdjustment
                    {
                        Product = product,
                        QuantityChange = command.StockQuantity,
                        StockBefore = 0,
                        StockAfter = command.StockQuantity,
                        Reason = InventoryReasons.OpeningStock,
                        Note = "Initial stock recorded when the product was created.",
                        AdjustedByUserId = userId,
                        CreatedAtUtc = now
                    });
                }

                await _db.SaveChangesAsync(cancellationToken);
                return OperationResult<int>.Success(product.Id);
            }, cancellationToken);
        }
        catch (DbUpdateException)
        {
            _db.ChangeTracker.Clear();
            return OperationResult<int>.Failure("Sku", "That SKU or barcode is already used by another product.");
        }
    }

    public async Task<OperationResult> UpdateAsync(ProductCommand command, CancellationToken cancellationToken = default)
    {
        var errors = await ValidateAsync(command, command.Id, cancellationToken);
        if (errors.Count > 0)
        {
            return OperationResult.Failure(errors);
        }

        var product = await _db.Products.FirstOrDefaultAsync(p => p.Id == command.Id, cancellationToken);
        if (product is null)
        {
            return OperationResult.Failure("Id", "Product not found.");
        }

        product.Name = command.Name.Trim();
        product.Sku = NormalizeCode(command.Sku);
        product.Barcode = NormalizeCode(command.Barcode);
        product.CategoryId = command.CategoryId;
        product.BranchId = command.BranchId is > 0 ? command.BranchId : null;
        product.UnitPrice = Money.RoundKhr(command.UnitPriceKhr);
        product.CostPrice = Money.RoundKhr(command.CostPriceKhr);
        product.IsTaxable = command.IsTaxable;
        product.ReorderThreshold = command.ReorderThreshold;
        product.UpdatedAtUtc = _timeProvider.GetUtcNow().UtcDateTime;
        // StockQuantity is deliberately not editable here. Inventory adjustments own stock movements.

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
            return OperationResult.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            _db.ChangeTracker.Clear();
            return OperationResult.Failure("Id", "This product was changed by someone else. Reload it and try again.");
        }
        catch (DbUpdateException)
        {
            _db.ChangeTracker.Clear();
            return OperationResult.Failure("Sku", "That SKU or barcode is already used by another product.");
        }
    }

    public async Task<OperationResult<bool>> ToggleActiveAsync(int id, CancellationToken cancellationToken = default)
    {
        var product = await _db.Products.Include(p => p.Category).FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (product is null)
        {
            return OperationResult<bool>.Failure("Id", "Product not found.");
        }

        if (!product.IsActive && !product.Category.IsActive)
        {
            return OperationResult<bool>.Failure("Id", "Activate the product's category before reactivating this product.");
        }

        product.IsActive = !product.IsActive;
        product.UpdatedAtUtc = _timeProvider.GetUtcNow().UtcDateTime;
        await _db.SaveChangesAsync(cancellationToken);
        return OperationResult<bool>.Success(product.IsActive);
    }

    private async Task<Dictionary<string, string[]>> ValidateAsync(ProductCommand command, int? productId, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();

        void Add(string key, string message)
        {
            if (!errors.TryGetValue(key, out var list))
            {
                list = [];
                errors[key] = list;
            }

            errors[key] = [.. list, message];
        }

        var name = (command.Name ?? string.Empty).Trim();
        var sku = NormalizeCode(command.Sku);
        var barcode = NormalizeCode(command.Barcode);

        if (name.Length is < 1 or > 120)
        {
            Add(nameof(command.Name), "Product name is required (maximum 120 characters).");
        }

        if (!SkuRegex().IsMatch(sku))
        {
            Add(nameof(command.Sku), "SKU must be 2–32 characters: letters, numbers, hyphen, underscore or dot.");
        }

        if (!BarcodeRegex().IsMatch(barcode))
        {
            Add(nameof(command.Barcode), "Barcode must be 4–32 characters: letters, numbers, hyphen, underscore or dot.");
        }

        if (command.CategoryId <= 0)
        {
            Add(nameof(command.CategoryId), "Choose a category.");
        }
        else if (!await _db.Categories.AnyAsync(c => c.Id == command.CategoryId && c.IsActive, cancellationToken))
        {
            Add(nameof(command.CategoryId), "Choose an active category.");
        }

        if (command.BranchId is not null &&
            !await _db.Branches.AnyAsync(b => b.Id == command.BranchId.Value, cancellationToken))
        {
            Add(nameof(command.BranchId), "Choose a valid branch, or leave it shared across all branches.");
        }

        if (command.UnitPriceKhr is <= 0m or > MaxMoneyKhr)
        {
            Add(nameof(command.UnitPriceKhr), "Unit price must be greater than 0 and no more than 1,000,000,000 KHR.");
        }
        else if (command.UnitPriceKhr != decimal.Truncate(command.UnitPriceKhr))
        {
            Add(nameof(command.UnitPriceKhr), "Unit price must be in whole riel.");
        }

        if (command.CostPriceKhr is < 0m or > MaxMoneyKhr)
        {
            Add(nameof(command.CostPriceKhr), "Cost must be between 0 and 1,000,000,000 KHR.");
        }
        else if (command.CostPriceKhr != decimal.Truncate(command.CostPriceKhr))
        {
            Add(nameof(command.CostPriceKhr), "Cost must be in whole riel.");
        }

        if (command.ReorderThreshold is < 0 or > MaxStock)
        {
            Add(nameof(command.ReorderThreshold), "Reorder threshold must be between 0 and 1,000,000.");
        }

        if (productId is null && command.StockQuantity is < 0 or > MaxStock)
        {
            Add(nameof(command.StockQuantity), "Opening stock must be between 0 and 1,000,000.");
        }

        if (SkuRegex().IsMatch(sku) &&
            await _db.Products.AnyAsync(p => p.Sku == sku && (productId == null || p.Id != productId.Value), cancellationToken))
        {
            Add(nameof(command.Sku), "That SKU is already used by another product.");
        }

        if (BarcodeRegex().IsMatch(barcode) &&
            await _db.Products.AnyAsync(p => p.Barcode == barcode && (productId == null || p.Id != productId.Value), cancellationToken))
        {
            Add(nameof(command.Barcode), "That barcode is already used by another product.");
        }

        return errors;
    }

    private static string NormalizeCode(string? value)
        => (value ?? string.Empty).Trim().ToUpperInvariant();

    [System.Text.RegularExpressions.GeneratedRegex(@"^[A-Z0-9][A-Z0-9._-]{1,31}$")]
    private static partial System.Text.RegularExpressions.Regex SkuRegex();

    [System.Text.RegularExpressions.GeneratedRegex(@"^[A-Z0-9][A-Z0-9._-]{3,31}$")]
    private static partial System.Text.RegularExpressions.Regex BarcodeRegex();
}
