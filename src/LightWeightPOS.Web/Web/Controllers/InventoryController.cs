using LightWeightPOS.Web.Helpers;
using System.Security.Claims;
using LightWeightPOS.Application.Branches;
using LightWeightPOS.Application.Inventory;
using LightWeightPOS.Authorization;
using LightWeightPOS.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LightWeightPOS.Web.Controllers;

[Authorize(Roles = Roles.Management)]
public sealed class InventoryController : AppController
{
    private readonly InventoryService _inventory;
    private readonly BranchService _branches;

    public InventoryController(InventoryService inventory, BranchService branches)
    {
        _inventory = inventory;
        _branches = branches;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? search, long? branchId = null, bool lowStock = false, int page = 1, CancellationToken cancellationToken = default)
    {
        var filter = new InventoryFilter
        {
            Search = search,
            BranchId = branchId is > 0 ? branchId : null,
            LowStockOnly = lowStock,
            Page = page < 1 ? 1 : page,
            PageSize = 12
        };

        var viewModel = new InventoryIndexViewModel
        {
            Overview = await _inventory.GetOverviewAsync(filter, cancellationToken),
            Filter = filter,
            Branches = await _branches.GetOptionsAsync(cancellationToken: cancellationToken)
        };

        return View(viewModel);
    }

    [HttpGet]
    public async Task<IActionResult> Adjust(int id, CancellationToken cancellationToken)
    {
        var product = await _inventory.GetForAdjustmentAsync(id, cancellationToken);
        if (product is null)
        {
            return NotFound();
        }

        return View(BuildAdjustModel(product));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Adjust(int id, InventoryAdjustViewModel model, CancellationToken cancellationToken)
    {
        model.ProductId = id;

        if (model.Direction is not ("Add" or "Remove"))
        {
            ModelState.AddModelError(nameof(model.Direction), "Choose whether to add or remove stock.");
        }

        if (!ModelState.IsValid)
        {
            await PopulateAsync(model, id, cancellationToken);
            return View(model);
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Challenge();
        }

        var signedChange = model.Direction == "Remove" ? -model.Quantity : model.Quantity;
        var result = await _inventory.AdjustAsync(new StockAdjustmentCommand
        {
            ProductId = id,
            QuantityChange = signedChange,
            Reason = model.Reason,
            Note = model.Note
        }, userId, cancellationToken);

        if (!result.Succeeded)
        {
            AddErrors(result);
            await PopulateAsync(model, id, cancellationToken);
            // A failed adjustment did not move stock, so clear any stale selection-specific errors.
            return View(model);
        }

        var value = result.Value!;
        FlashSuccess($"Stock for \"{value.ProductName}\" adjusted from {value.StockBefore} to {value.StockAfter} ({value.Reason}).");
        return RedirectToAction(nameof(Index));
    }

    private static InventoryAdjustViewModel BuildAdjustModel(ProductStockInfo product) => new()
    {
        ProductId = product.ProductId,
        ProductName = product.Name,
        ProductSku = product.Sku,
        CurrentStock = product.StockQuantity,
        ReorderThreshold = product.ReorderThreshold,
        IsActive = product.IsActive,
        Direction = "Add",
        Quantity = 1,
        Reason = InventoryReasons.Manual[0],
        Reasons = InventoryReasons.Manual
    };

    private async Task PopulateAsync(InventoryAdjustViewModel model, int productId, CancellationToken cancellationToken)
    {
        var product = await _inventory.GetForAdjustmentAsync(productId, cancellationToken);
        if (product is not null)
        {
            model.ProductId = product.ProductId;
            model.ProductName = product.Name;
            model.ProductSku = product.Sku;
            model.CurrentStock = product.StockQuantity;
            model.ReorderThreshold = product.ReorderThreshold;
            model.IsActive = product.IsActive;
        }

        model.Reasons = InventoryReasons.Manual;
    }
}
