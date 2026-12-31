using LightWeightPOS.Web.Helpers;
using System.Security.Claims;
using LightWeightPOS.Application.Branches;
using LightWeightPOS.Application.Sales;
using LightWeightPOS.Authorization;
using LightWeightPOS.Domain.Enums;
using LightWeightPOS.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LightWeightPOS.Web.Controllers;

[Authorize]
public sealed class SalesController : AppController
{
    private readonly SalesService _sales;
    private readonly BranchService _branches;

    public SalesController(SalesService sales, BranchService branches)
    {
        _sales = sales;
        _branches = branches;
    }

    [HttpGet]
    public async Task<IActionResult> Index(
        string? search,
        DateTime? from,
        DateTime? to,
        PaymentMethod? method,
        long? branchId = null,
        int page = 1,
        CancellationToken cancellationToken = default)
    {
        var canViewAll = User.IsInRole(Roles.Manager) || User.IsInRole(Roles.Administrator);
        string? dateError = null;

        if (from is not null && to is not null && from.Value.Date > to.Value.Date)
        {
            dateError = "The From date must be on or before the To date. Showing all dates instead.";
            from = null;
            to = null;
        }

        var filter = new SalesFilter
        {
            Search = search,
            FromDate = from?.Date,
            ToDate = to?.Date,
            PaymentMethod = method,
            BranchId = branchId is > 0 ? branchId : null,
            Page = page < 1 ? 1 : page,
            PageSize = 12
        };

        var data = await _sales.GetIndexAsync(filter, CurrentUserId(), canViewAll, cancellationToken);
        return View(new SalesIndexViewModel
        {
            Data = data,
            Filter = filter,
            CanViewAll = canViewAll,
            DateError = dateError,
            Branches = await _branches.GetOptionsAsync(cancellationToken: cancellationToken)
        });
    }

    [HttpGet]
    public async Task<IActionResult> Details(long id, CancellationToken cancellationToken)
    {
        var canViewAll = User.IsInRole(Roles.Manager) || User.IsInRole(Roles.Administrator);
        var receipt = await _sales.GetReceiptAsync(id, CurrentUserId(), canViewAll, cancellationToken);
        return receipt is null ? NotFound() : View(receipt);
    }

    private string CurrentUserId() => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
}
