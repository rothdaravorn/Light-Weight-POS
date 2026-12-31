using System.ComponentModel.DataAnnotations;
using LightWeightPOS.Application.Branches;
using LightWeightPOS.Application.Inventory;

namespace LightWeightPOS.Web.ViewModels;

public sealed class InventoryIndexViewModel
{
    public required InventoryOverview Overview { get; init; }
    public required InventoryFilter Filter { get; init; }
    public IReadOnlyList<BranchOption> Branches { get; init; } = [];
}

public sealed class InventoryAdjustViewModel
{
    public int ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public string ProductSku { get; set; } = string.Empty;
    public int CurrentStock { get; set; }
    public int ReorderThreshold { get; set; }
    public bool IsActive { get; set; }

    [Required(ErrorMessage = "Choose whether to add or remove stock.")]
    [RegularExpression("^(Add|Remove)$", ErrorMessage = "Choose add or remove.")]
    [Display(Name = "Adjustment direction")]
    public string Direction { get; set; } = "Add";

    [Range(1, 1000000, ErrorMessage = "Enter a quantity between 1 and 1,000,000.")]
    [Display(Name = "Quantity")]
    public int Quantity { get; set; } = 1;

    [Required(ErrorMessage = "Choose a reason.")]
    [Display(Name = "Reason")]
    public string Reason { get; set; } = InventoryReasons.Manual[0];

    [StringLength(200, ErrorMessage = "Note must be 200 characters or fewer.")]
    [Display(Name = "Note (optional)")]
    public string? Note { get; set; }

    public IReadOnlyList<string> Reasons { get; set; } = InventoryReasons.Manual;
}
