using LightWeightPOS.Application.Common;
using LightWeightPOS.Application.Settings;
using LightWeightPOS.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace LightWeightPOS.Application.Catalog;

public sealed record CatalogCategoryDto(int Id, string Name, int ProductCount);

public sealed record CatalogProductDto(
    int Id,
    string Name,
    string Sku,
    string Barcode,
    int CategoryId,
    string CategoryName,
    decimal UnitPriceKhr,
    decimal UnitPriceUsd,
    bool IsTaxable,
    int StockQuantity,
    int ReorderThreshold,
    string StockStatus,
    string? ImageUrl);

public sealed record CatalogResponse(IReadOnlyList<CatalogCategoryDto> Categories, IReadOnlyList<CatalogProductDto> Products);

public sealed class CatalogService
{
    private readonly ApplicationDbContext _db;
    private readonly StoreSettingsService _settings;

    public CatalogService(ApplicationDbContext db, StoreSettingsService settings)
    {
        _db = db;
        _settings = settings;
    }

    /// <summary>
    /// Returns active products for the POS grid. Search matches name, SKU or barcode.
    /// Stock is read live so out-of-stock cards are disabled in the UI.
    /// </summary>
    public async Task<CatalogResponse> GetAsync(string? search, int? categoryId, long? branchId = null, CancellationToken cancellationToken = default)
    {
        var settings = await _settings.GetAsync(cancellationToken);
        var exchangeRate = settings.ExchangeRateKhrPerUsd;
        var term = (search ?? string.Empty).Trim();
        if (term.Length > 80)
        {
            term = term[..80];
        }

        var query = _db.Products.AsNoTracking().Where(p => p.IsActive && p.Category.IsActive);
        if (branchId is > 0)
        {
            var branchFilter = branchId.Value;
            query = query.Where(p => p.BranchId == null || p.BranchId == branchFilter);
        }

        if (categoryId is > 0)
        {
            query = query.Where(p => p.CategoryId == categoryId.Value);
        }

        if (term.Length > 0)
        {
            query = query.Where(p =>
                p.Name.Contains(term) ||
                p.Sku.Contains(term) ||
                p.Barcode.Contains(term));
        }

        var rows = await query
            .OrderBy(p => p.Category.Name)
            .ThenBy(p => p.Name)
            .Select(p => new
            {
                p.Id,
                p.Name,
                p.Sku,
                p.Barcode,
                p.CategoryId,
                CategoryName = p.Category.Name,
                p.UnitPrice,
                p.IsTaxable,
                p.StockQuantity,
                p.ReorderThreshold,
                p.ImagePath
            })
            .ToListAsync(cancellationToken);

        var products = rows.Select(p => new CatalogProductDto(
            p.Id,
            p.Name,
            p.Sku,
            p.Barcode,
            p.CategoryId,
            p.CategoryName,
            p.UnitPrice,
            Money.ToUsd(p.UnitPrice, exchangeRate),
            p.IsTaxable,
            p.StockQuantity,
            p.ReorderThreshold,
            StockStatus(p.StockQuantity, p.ReorderThreshold),
            string.IsNullOrWhiteSpace(p.ImagePath) ? null : $"/{p.ImagePath}")).ToList();

        var categoryQuery = _db.Categories.AsNoTracking().Where(c => c.IsActive);
        var categoryRows = await categoryQuery
            .OrderBy(c => c.Name)
            .Select(c => new
            {
                c.Id,
                c.Name,
                ProductCount = c.Products.Count(p => p.IsActive
                    && (branchId == null || branchId <= 0 || p.BranchId == null || p.BranchId == branchId))
            })
            .ToListAsync(cancellationToken);
        var categories = categoryRows
            .Select(c => new CatalogCategoryDto(c.Id, c.Name, c.ProductCount))
            .ToList();

        return new CatalogResponse(categories, products);
    }

    public static string StockStatus(int stockQuantity, int reorderThreshold)
    {
        if (stockQuantity <= 0)
        {
            return "out";
        }

        return stockQuantity <= reorderThreshold ? "low" : "ok";
    }
}
