using LightWeightPOS.Application.Common;
using LightWeightPOS.Application.Settings;
using LightWeightPOS.Domain.Enums;
using LightWeightPOS.Infrastructure.Data;
using LightWeightPOS.Infrastructure.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LightWeightPOS.Application.Sales;

public sealed class SalesService
{
    private readonly ApplicationDbContext _db;
    private readonly StoreSettingsService _settings;
    private readonly StoreOptions _storeOptions;

    public SalesService(ApplicationDbContext db, StoreSettingsService settings, IOptions<StoreOptions> storeOptions)
    {
        _db = db;
        _settings = settings;
        _storeOptions = storeOptions.Value;
    }

    /// <summary>
    /// Searches completed sales. Cashiers are always filtered to their own sales in the query
    /// (not just hidden in the UI); managers and administrators may view all.
    /// </summary>
    public async Task<SalesIndexData> GetIndexAsync(
        SalesFilter filter,
        string cashierId,
        bool includeAllCashiers,
        CancellationToken cancellationToken = default)
    {
        var timeZone = TimeZoneHelper.Resolve(_storeOptions.TimeZoneId);
        var query = _db.Sales.AsNoTracking().Include(s => s.Payment).Include(s => s.Cashier).AsQueryable();

        if (!includeAllCashiers)
        {
            query = query.Where(s => s.CashierId == cashierId);
        }

        if (filter.BranchId is > 0)
        {
            var branchId = filter.BranchId.Value;
            query = query.Where(s => s.BranchId == branchId);
        }

        var term = (filter.Search ?? string.Empty).Trim();
        if (term.Length > 0)
        {
            if (term.Length > 80)
            {
                term = term[..80];
            }

            query = query.Where(s => s.ReceiptNumber.Contains(term) || s.Cashier.FullName.Contains(term));
        }

        if (filter.FromDate is { } from)
        {
            var startUtc = TimeZoneHelper.ToUtc(from.Date, timeZone);
            query = query.Where(s => s.CreatedAtUtc >= startUtc);
        }

        if (filter.ToDate is { } to)
        {
            var endUtc = TimeZoneHelper.ToUtc(to.Date.AddDays(1), timeZone);
            query = query.Where(s => s.CreatedAtUtc < endUtc);
        }

        if (filter.PaymentMethod is { } method)
        {
            query = query.Where(s => s.Payment != null && s.Payment.Method == method);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var totalMatchingKhr = Money.RoundKhr(await query.Select(s => (decimal?)s.TotalKhr).SumAsync(cancellationToken) ?? 0m);
        var totalMatchingUsd = Money.RoundUsd(await query.Select(s => (decimal?)s.TotalUsd).SumAsync(cancellationToken) ?? 0m);

        var pageSize = Math.Clamp(filter.PageSize, 1, 50);
        var totalPages = totalCount == 0 ? 1 : (int)Math.Ceiling(totalCount / (double)pageSize);
        var page = Math.Clamp(filter.Page, 1, totalPages);

        var rows = await query
            .OrderByDescending(s => s.CreatedAtUtc)
            .ThenByDescending(s => s.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(s => new
            {
                s.Id,
                s.ReceiptNumber,
                s.CreatedAtUtc,
                CashierName = s.Cashier.FullName,
                ItemCount = s.Items.Count,
                PaymentMethod = s.Payment!.Method,
                PaymentCurrency = s.Payment.Currency,
                s.TotalKhr,
                s.TotalUsd,
                BranchName = s.Branch != null ? s.Branch.Name : null
            })
            .ToListAsync(cancellationToken);

        var items = rows.Select(s => new SaleListItem(
            s.Id,
            s.ReceiptNumber,
            s.CreatedAtUtc,
            TimeZoneHelper.FormatLocal(s.CreatedAtUtc, timeZone, "dd MMM yyyy, HH:mm"),
            s.CashierName,
            s.ItemCount,
            s.PaymentMethod,
            s.PaymentCurrency,
            s.TotalKhr,
            s.TotalUsd,
            s.BranchName)).ToList();

        return new SalesIndexData
        {
            Sales = new PagedResult<SaleListItem>(items, page, pageSize, totalCount),
            TotalMatchingKhr = totalMatchingKhr,
            TotalMatchingUsd = totalMatchingUsd,
            TotalMatchingCount = totalCount
        };
    }

    /// <summary>Returns sale details/receipt data only when the caller may see the sale.</summary>
    public async Task<ReceiptData?> GetReceiptAsync(
        long saleId,
        string userId,
        bool canViewAll,
        CancellationToken cancellationToken = default)
    {
        var sale = await _db.Sales.AsNoTracking()
            .Include(s => s.Items)
            .Include(s => s.Payment)
            .Include(s => s.Cashier)
            .Include(s => s.Branch)
            .FirstOrDefaultAsync(s => s.Id == saleId, cancellationToken);

        if (sale is null)
        {
            return null;
        }

        if (!canViewAll && !string.Equals(sale.CashierId, userId, StringComparison.Ordinal))
        {
            return null;
        }

        if (sale.Payment is null)
        {
            return null;
        }

        var settings = await _settings.GetAsync(cancellationToken);
        var timeZone = TimeZoneHelper.Resolve(_storeOptions.TimeZoneId);

        return new ReceiptData
        {
            SaleId = sale.Id,
            ReceiptNumber = sale.ReceiptNumber,
            CreatedAtUtc = sale.CreatedAtUtc,
            CreatedAtLocal = TimeZoneHelper.FormatLocal(sale.CreatedAtUtc, timeZone, "dd MMM yyyy, HH:mm"),
            CashierName = sale.Cashier.FullName,
            StoreName = settings.StoreName,
            StoreAddress = settings.Address,
            StorePhone = settings.Phone,
            ReceiptFooter = settings.ReceiptFooter,
            LogoPath = settings.LogoPath,
            BranchName = sale.Branch?.Name,
            Items = sale.Items
                .OrderBy(i => i.Id)
                .Select(i => new ReceiptItemData(i.ProductName, i.Sku, i.Quantity, i.UnitPriceKhr, i.LineTotalKhr, i.IsTaxable))
                .ToList(),
            SubtotalKhr = sale.SubtotalKhr,
            SubtotalUsd = sale.SubtotalUsd,
            DiscountPercent = sale.DiscountPercent,
            DiscountTotalKhr = sale.DiscountTotalKhr,
            DiscountTotalUsd = sale.DiscountTotalUsd,
            TaxRatePercent = sale.TaxRatePercent,
            TaxTotalKhr = sale.TaxTotalKhr,
            TaxTotalUsd = sale.TaxTotalUsd,
            TotalKhr = sale.TotalKhr,
            TotalUsd = sale.TotalUsd,
            ExchangeRateKhrPerUsd = sale.ExchangeRateKhrPerUsd,
            Payment = new ReceiptPaymentData(
                sale.Payment.Method,
                sale.Payment.Status,
                sale.Payment.Currency,
                sale.Payment.Provider,
                sale.Payment.ExternalReference,
                sale.Payment.AmountKhr,
                sale.Payment.AmountUsd,
                sale.Payment.AmountTendered,
                sale.Payment.ChangeAmount,
                sale.Payment.ChangeAmountKhr,
                sale.Payment.ChangeAmountUsd,
                sale.Payment.ExchangeRateKhrPerUsd,
                TimeZoneHelper.FormatLocal(sale.Payment.PaidAtUtc, timeZone, "dd MMM yyyy, HH:mm"))
        };
    }
}
