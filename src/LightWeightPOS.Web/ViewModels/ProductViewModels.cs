using System.ComponentModel.DataAnnotations;
using LightWeightPOS.Application.Branches;
using LightWeightPOS.Application.Categories;
using LightWeightPOS.Application.Common;
using LightWeightPOS.Application.Products;

namespace LightWeightPOS.Web.ViewModels;

public sealed class ProductIndexViewModel
{
    public required PagedResult<ProductListItem> Products { get; init; }
    public required ProductFilter Filter { get; init; }
    public required IReadOnlyList<CategoryOption> Categories { get; init; }
    public IReadOnlyList<BranchOption> Branches { get; init; } = [];
}

public sealed class ProductFormViewModel
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Enter the product name.")]
    [StringLength(120, ErrorMessage = "Product name must be 120 characters or fewer.")]
    [Display(Name = "Product name")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "Enter a SKU.")]
    [StringLength(32, MinimumLength = 2, ErrorMessage = "SKU must be 2–32 characters.")]
    [RegularExpression(@"^[A-Za-z0-9][A-Za-z0-9._-]{1,31}$", ErrorMessage = "Use letters, numbers, hyphen, underscore or dot. Start with a letter or number.")]
    [Display(Name = "SKU")]
    public string Sku { get; set; } = string.Empty;

    [Required(ErrorMessage = "Enter a barcode.")]
    [StringLength(32, MinimumLength = 4, ErrorMessage = "Barcode must be 4–32 characters.")]
    [RegularExpression(@"^[A-Za-z0-9][A-Za-z0-9._-]{3,31}$", ErrorMessage = "Use letters, numbers, hyphen, underscore or dot. Start with a letter or number.")]
    [Display(Name = "Barcode")]
    public string Barcode { get; set; } = string.Empty;

    [Range(1, int.MaxValue, ErrorMessage = "Choose a category.")]
    [Display(Name = "Category")]
    public int CategoryId { get; set; }

    [Display(Name = "Branch")]
    public long? BranchId { get; set; }

    [Range(typeof(decimal), "1", "1000000000", ErrorMessage = "Enter a unit price greater than 0.")]
    [Display(Name = "Unit price (KHR)")]
    public decimal UnitPriceKhr { get; set; }

    [Range(typeof(decimal), "0", "1000000000", ErrorMessage = "Enter a cost of 0 or more.")]
    [Display(Name = "Cost price (KHR)")]
    public decimal CostPriceKhr { get; set; }

    [Display(Name = "Charge store tax on this product")]
    public bool IsTaxable { get; set; } = true;

    [Range(0, 1000000, ErrorMessage = "Opening stock must be between 0 and 1,000,000.")]
    [Display(Name = "Opening stock")]
    public int StockQuantity { get; set; }

    [Range(0, 1000000, ErrorMessage = "Reorder threshold must be between 0 and 1,000,000.")]
    [Display(Name = "Reorder threshold")]
    public int ReorderThreshold { get; set; } = 5;

    public bool IsEdit { get; set; }
    public bool IsActive { get; set; } = true;
    public int CurrentStock { get; set; }
    public IReadOnlyList<CategoryOption> Categories { get; set; } = [];
    public IReadOnlyList<BranchOption> Branches { get; set; } = [];

    [Display(Name = "Product photo (optional)")]
    public IFormFile? ImageFile { get; set; }
    public string? ImagePath { get; set; }
}

public sealed class CategoryIndexViewModel
{
    public required IReadOnlyList<CategoryListItem> Categories { get; init; }
    public CategoryCreateInput NewCategory { get; init; } = new();
}

public sealed class CategoryCreateInput
{
    [Required(ErrorMessage = "Enter a category name.")]
    [StringLength(80, MinimumLength = 2, ErrorMessage = "Category name must be 2–80 characters.")]
    [Display(Name = "New category name")]
    public string Name { get; set; } = string.Empty;
}

public sealed class CategoryFormViewModel
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Enter a category name.")]
    [StringLength(80, MinimumLength = 2, ErrorMessage = "Category name must be 2–80 characters.")]
    [Display(Name = "Category name")]
    public string Name { get; set; } = string.Empty;

    public bool IsActive { get; set; }
    public int ProductCount { get; set; }
}
