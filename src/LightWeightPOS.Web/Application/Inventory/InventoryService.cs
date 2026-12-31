using LightWeightPOS.Application.Catalog;
using LightWeightPOS.Application.Checkout;
using LightWeightPOS.Application.Common;
using LightWeightPOS.Domain.Entities;
using LightWeightPOS.Infrastructure.Data;
using LightWeightPOS.Infrastructure.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LightWeightPOS.Application.Inventory;

public sealed class InventoryService
{
    private const int MaxAdjustmentMagnitude = 1_000_000;

    private readonly ApplicationDbContext _db;
    private readonly ITransactionCoordinator _transactions;
    private readonly TimeProvider _timeProvider;
    private readonly StoreOptions _storeOptions;

    public InventoryService(
        ApplicationDbContext db,
        ITransactionCoordinator transactions,
        TimeProvider timeProvider,
        IOptions<StoreOptions> storeOptions)
    {
        _db = db;
        _transactions = transactions;
        _timeProvider = timeProvider;
        _storeOptions = storeOptions.Value;
    }

    public async Task<InventoryOverview> GetOverviewAsync(InventoryFilter filter, CancellationToken cancellationToken = default)
    {
        var timeZone = TimeZoneHelper.Resolve(_storeOptions.TimeZoneId);
        var term = (filter.Search ?? string.Empty).Trim();
        if (term.Length > 80)
        {
            term = term[..80];
        }

        var query = _db.Products.AsNoTracking().Include(p => p.Category).AsQueryable();
        if (term.Length > 0)
        {
            query = query.Where(p => p.Name.Contains(term) || p.Sku.Contains(term) || p.Barcode.Contains(term));
        }

        if (filter.BranchId is > 0)
        {
            // Shared products (no branch) are stocked by every branch.
            var branchId = filter.BranchId.Value;
            query = query.Where(p => p.BranchId == branchId || p.BranchId == null);
        }

        if (filter.LowStockOnly)
        {
            // Reorder alerts apply only to active products; deactivated products are never restocked.
            query = query.Where(p => p.IsActive && p.StockQuantity <= p.ReorderThreshold);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var pageSize = Math.Clamp(filter.PageSize, 1, 50);
        var totalPages = totalCount == 0 ? 1 : (int)Math.Ceiling(totalCount / (double)pageSize);
        var page = Math.Clamp(filter.Page, 1, totalPages);

        var rows = await query
            .OrderBy(p => p.StockQuantity <= p.ReorderThreshold ? 0 : 1)
            .ThenBy(p => p.StockQuantity)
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
                p.StockQuantity,
                p.ReorderThreshold,
                p.UnitPrice,
                p.CostPrice,
                p.IsActive,
                BranchName = p.Branch != null ? p.Branch.Name : null
            })
            .ToListAsync(cancellationToken);

        var items = rows.Select(p => new InventoryRow(
            p.Id,
            p.Name,
            p.Sku,
            p.Barcode,
            p.CategoryName,
            p.StockQuantity,
            p.ReorderThreshold,
            p.UnitPrice,
            p.CostPrice,
            p.IsActive,
            CatalogService.StockStatus(p.StockQuantity, p.ReorderThreshold),
            p.BranchName)).ToList();

        var activeProducts = _db.Products.AsNoTracking().Where(p => p.IsActive);
        if (filter.BranchId is > 0)
        {
            var branchId = filter.BranchId.Value;
            activeProducts = activeProducts.Where(p => p.BranchId == branchId || p.BranchId == null);
        }

        var activeProductCount = await activeProducts.CountAsync(cancellationToken);
        var lowStockCount = await activeProducts.CountAsync(p => p.StockQuantity <= p.ReorderThreshold, cancellationToken);
        var outOfStockCount = await activeProducts.CountAsync(p => p.StockQuantity <= 0, cancellationToken);
        var inventoryValue = await activeProducts
            .Select(p => (decimal?)(p.StockQuantity * p.CostPrice))
            .SumAsync(cancellationToken) ?? 0m;

        var adjustmentQuery = _db.StockAdjustments.AsNoTracking()
            .Include(a => a.Product)
            .Include(a => a.AdjustedByUser)
            .AsQueryable();
        if (filter.BranchId is > 0)
        {
            var branchId = filter.BranchId.Value;
            adjustmentQuery = adjustmentQuery.Where(a => a.Product.BranchId == branchId || a.Product.BranchId == null);
        }

        var adjustmentEntities = await adjustmentQuery
            .OrderByDescending(a => a.CreatedAtUtc)
            .ThenByDescending(a => a.Id)
            .Take(12)
            .ToListAsync(cancellationToken);

        var recentAdjustments = adjustmentEntities.Select(a => new AdjustmentRow(
            a.Id,
            a.CreatedAtUtc,
            TimeZoneHelper.FormatLocal(a.CreatedAtUtc, timeZone, "dd MMM yyyy, HH:mm"),
            a.ProductId,
            a.Product.Name,
            a.Product.Sku,
            a.QuantityChange,
            a.StockBefore,
            a.StockAfter,
            a.Reason,
            a.Note,
            a.AdjustedByUser.FullName)).ToList();

        return new InventoryOverview(
            new PagedResult<InventoryRow>(items, page, pageSize, totalCount),
            activeProductCount,
            lowStockCount,
            outOfStockCount,
            Money.RoundKhr(inventoryValue),
            recentAdjustments);
    }

    public async Task<ProductStockInfo?> GetForAdjustmentAsync(int productId, CancellationToken cancellationToken = default)
    {
        return await _db.Products.AsNoTracking()
            .Where(p => p.Id == productId)
            .Select(p => new ProductStockInfo(p.Id, p.Name, p.Sku, p.StockQuantity, p.ReorderThreshold, p.IsActive))
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>Applies a manual stock movement and writes an immutable audit row in one transaction.</summary>
    public async Task<OperationResult<StockAdjustmentResult>> AdjustAsync(
        StockAdjustmentCommand command,
        string adjustedByUserId,
        CancellationToken cancellationToken = default)
    {
        var errors = new Dictionary<string, string[]>();

        if (command.QuantityChange == 0)
        {
            errors["Quantity"] = ["Enter a quantity greater than zero."];
        }
        else if (Math.Abs((long)command.QuantityChange) > MaxAdjustmentMagnitude)
        {
            errors["Quantity"] = ["Adjustment quantity is too large."];
        }

        var reason = (command.Reason ?? string.Empty).Trim();
        if (!InventoryReasons.Manual.Contains(reason, StringComparer.Ordinal))
        {
            errors["Reason"] = ["Choose a valid adjustment reason."];
        }

        var note = string.IsNullOrWhiteSpace(command.Note) ? null : command.Note.Trim();
        if (note is { Length: > 200 })
        {
            errors["Note"] = ["Note must be 200 characters or fewer."];
        }

        if (errors.Count > 0)
        {
            return OperationResult<StockAdjustmentResult>.Failure(errors);
        }

        try
        {
            return await _transactions.ExecuteAsync(async () =>
            {
                var product = await _db.Products.FirstOrDefaultAsync(p => p.Id == command.ProductId, cancellationToken);
                if (product is null)
                {
                    return OperationResult<StockAdjustmentResult>.Failure("ProductId", "Product not found.");
                }

                var stockBefore = product.StockQuantity;
                var stockAfter = stockBefore + command.QuantityChange;
                if (stockAfter < 0)
                {
                    return OperationResult<StockAdjustmentResult>.Failure(
                        "Quantity",
                        $"This adjustment would bring stock below zero. Current stock is {stockBefore}.");
                }

                var now = _timeProvider.GetUtcNow().UtcDateTime;
                product.StockQuantity = stockAfter;
                product.UpdatedAtUtc = now;

                var adjustment = new StockAdjustment
                {
                    ProductId = product.Id,
                    QuantityChange = command.QuantityChange,
                    StockBefore = stockBefore,
                    StockAfter = stockAfter,
                    Reason = reason,
                    Note = note,
                    AdjustedByUserId = adjustedByUserId,
                    CreatedAtUtc = now
                };
                _db.StockAdjustments.Add(adjustment);

                await _db.SaveChangesAsync(cancellationToken);

                return OperationResult<StockAdjustmentResult>.Success(new StockAdjustmentResult(
                    adjustment.Id,
                    product.Id,
                    product.Name,
                    stockBefore,
                    stockAfter,
                    command.QuantityChange,
                    reason));
            }, cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            _db.ChangeTracker.Clear();
            return OperationResult<StockAdjustmentResult>.Failure("Quantity", "Stock changed while saving. Reload the product and try the adjustment again.");
        }
    }
}
