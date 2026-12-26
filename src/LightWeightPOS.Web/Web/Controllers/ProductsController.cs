using LightWeightPOS.Web.Helpers;
using System.Security.Claims;
using LightWeightPOS.Application.Categories;
using LightWeightPOS.Application.Products;
using LightWeightPOS.Authorization;
using LightWeightPOS.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LightWeightPOS.Web.Controllers;

[Authorize]
public sealed class ProductsController : AppController
{
    private readonly ProductService _products;
    private readonly CategoryService _categories;

    public ProductsController(ProductService products, CategoryService categories)
    {
        _products = products;
        _categories = categories;
    }

    [HttpGet]
    public async Task<IActionResult> Index(
        string? search,
        int? categoryId,
        string? status,
        bool lowStock = false,
        int page = 1,
        CancellationToken cancellationToken = default)
    {
        bool? active = status switch
        {
            "active" => true,
            "inactive" => false,
            _ => null
        };

        var filter = new ProductFilter
        {
            Search = search,
            CategoryId = categoryId,
            IsActive = active,
            LowStockOnly = lowStock,
            Page = page < 1 ? 1 : page,
            PageSize = 12
        };

        var viewModel = new ProductIndexViewModel
        {
            Products = await _products.GetPagedAsync(filter, cancellationToken),
            Filter = filter,
            Categories = await _categories.GetOptionsAsync(includeInactive: true, cancellationToken)
        };

        return View(viewModel);
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id, CancellationToken cancellationToken)
    {
        var product = await _products.GetByIdAsync(id, cancellationToken);
        return product is null ? NotFound() : View(product);
    }

    [HttpGet]
    [Authorize(Roles = Roles.Management)]
    public async Task<IActionResult> Create(CancellationToken cancellationToken)
    {
        var model = new ProductFormViewModel
        {
            IsTaxable = true,
            ReorderThreshold = 5,
            StockQuantity = 0
        };
        await LoadCategoriesAsync(model, cancellationToken);
        return View("Form", model);
    }

    [HttpPost]
    [Authorize(Roles = Roles.Management)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ProductFormViewModel model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            await LoadCategoriesAsync(model, cancellationToken);
            return View("Form", model);
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Challenge();
        }

        var result = await _products.CreateAsync(ToCommand(model), userId, cancellationToken);
        if (!result.Succeeded)
        {
            AddErrors(result);
            await LoadCategoriesAsync(model, cancellationToken);
            return View("Form", model);
        }

        FlashSuccess($"\"{model.Name.Trim()}\" was added to the catalogue.");
        return RedirectToAction(nameof(Details), new { id = result.Value });
    }

    [HttpGet]
    [Authorize(Roles = Roles.Management)]
    public async Task<IActionResult> Edit(int id, CancellationToken cancellationToken)
    {
        var product = await _products.GetByIdAsync(id, cancellationToken);
        if (product is null)
        {
            return NotFound();
        }

        var model = ToForm(product);
        await LoadCategoriesAsync(model, cancellationToken);
        return View("Form", model);
    }

    [HttpPost]
    [Authorize(Roles = Roles.Management)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, ProductFormViewModel model, CancellationToken cancellationToken)
    {
        model.Id = id;
        model.IsEdit = true;

        if (!ModelState.IsValid)
        {
            await PopulateEditContextAsync(model, cancellationToken);
            return View("Form", model);
        }

        var result = await _products.UpdateAsync(ToCommand(model), cancellationToken);
        if (!result.Succeeded)
        {
            AddErrors(result);
            await PopulateEditContextAsync(model, cancellationToken);
            return View("Form", model);
        }

        FlashSuccess($"\"{model.Name.Trim()}\" was updated.");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [Authorize(Roles = Roles.Management)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleActive(int id, string? returnUrl, CancellationToken cancellationToken)
    {
        var result = await _products.ToggleActiveAsync(id, cancellationToken);
        if (result.Succeeded)
        {
            FlashSuccess(result.Value ? "Product reactivated." : "Product deactivated. It no longer appears at checkout.");
        }
        else
        {
            FlashError(string.Join(" ", result.Errors.Values.SelectMany(v => v)));
        }

        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return LocalRedirect(returnUrl);
        }

        return RedirectToAction(nameof(Details), new { id });
    }

    private async Task LoadCategoriesAsync(ProductFormViewModel model, CancellationToken cancellationToken)
    {
        model.Categories = await _categories.GetOptionsAsync(includeInactive: true, cancellationToken);
    }

    private async Task PopulateEditContextAsync(ProductFormViewModel model, CancellationToken cancellationToken)
    {
        var existing = await _products.GetByIdAsync(model.Id, cancellationToken);
        model.IsEdit = true;
        model.IsActive = existing?.IsActive ?? true;
        model.CurrentStock = existing?.StockQuantity ?? 0;
        await LoadCategoriesAsync(model, cancellationToken);
    }

    private static ProductCommand ToCommand(ProductFormViewModel model) => new()
    {
        Id = model.Id,
        Name = model.Name,
        Sku = model.Sku,
        Barcode = model.Barcode,
        CategoryId = model.CategoryId,
        UnitPriceUsd = model.UnitPriceUsd,
        CostPriceUsd = model.CostPriceUsd,
        IsTaxable = model.IsTaxable,
        StockQuantity = model.StockQuantity,
        ReorderThreshold = model.ReorderThreshold
    };

    private static ProductFormViewModel ToForm(ProductEditData product) => new()
    {
        Id = product.Id,
        Name = product.Name,
        Sku = product.Sku,
        Barcode = product.Barcode,
        CategoryId = product.CategoryId,
        UnitPriceUsd = product.UnitPriceUsd,
        CostPriceUsd = product.CostPriceUsd,
        IsTaxable = product.IsTaxable,
        StockQuantity = product.StockQuantity,
        CurrentStock = product.StockQuantity,
        ReorderThreshold = product.ReorderThreshold,
        IsActive = product.IsActive,
        IsEdit = true
    };
}
