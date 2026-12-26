using LightWeightPOS.Web.Helpers;
using LightWeightPOS.Application.Categories;
using LightWeightPOS.Authorization;
using LightWeightPOS.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LightWeightPOS.Web.Controllers;

[Authorize(Roles = Roles.Management)]
public sealed class CategoriesController : AppController
{
    private readonly CategoryService _categories;

    public CategoriesController(CategoryService categories)
    {
        _categories = categories;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        return View(new CategoryIndexViewModel { Categories = await _categories.GetAllAsync(cancellationToken) });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CategoryCreateInput input, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return View("Index", new CategoryIndexViewModel
            {
                Categories = await _categories.GetAllAsync(cancellationToken),
                NewCategory = input
            });
        }

        var result = await _categories.CreateAsync(new CategoryCommand { Name = input.Name }, cancellationToken);
        if (!result.Succeeded)
        {
            // The create form binds the nested NewCategory.Name field.
            foreach (var (_, messages) in result.Errors)
            {
                foreach (var message in messages)
                {
                    ModelState.AddModelError("NewCategory.Name", message);
                }
            }

            return View("Index", new CategoryIndexViewModel
            {
                Categories = await _categories.GetAllAsync(cancellationToken),
                NewCategory = input
            });
        }

        FlashSuccess($"Category \"{input.Name.Trim()}\" was added.");
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id, CancellationToken cancellationToken)
    {
        var category = await _categories.GetByIdAsync(id, cancellationToken);
        if (category is null)
        {
            return NotFound();
        }

        return View("Form", new CategoryFormViewModel
        {
            Id = category.Id,
            Name = category.Name,
            IsActive = category.IsActive,
            ProductCount = category.ProductCount
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, CategoryFormViewModel model, CancellationToken cancellationToken)
    {
        model.Id = id;
        if (!ModelState.IsValid)
        {
            return View("Form", model);
        }

        var result = await _categories.UpdateAsync(new CategoryCommand { Id = id, Name = model.Name }, cancellationToken);
        if (!result.Succeeded)
        {
            AddErrors(result);
            return View("Form", model);
        }

        FlashSuccess($"Category \"{model.Name.Trim()}\" was updated.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleActive(int id, CancellationToken cancellationToken)
    {
        var result = await _categories.ToggleActiveAsync(id, cancellationToken);
        if (result.Succeeded)
        {
            FlashSuccess(result.Value ? "Category reactivated." : "Category deactivated.");
        }
        else
        {
            FlashError(string.Join(" ", result.Errors.Values.SelectMany(v => v)));
        }

        return RedirectToAction(nameof(Index));
    }
}
