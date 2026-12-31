using System.ComponentModel.DataAnnotations;
using LightWeightPOS.Application.Branches;

namespace LightWeightPOS.Web.ViewModels;

public sealed class BranchIndexViewModel
{
    public IReadOnlyList<BranchDto> Branches { get; set; } = [];
    public BranchCreateInput NewBranch { get; set; } = new();
}

public sealed class BranchCreateInput
{
    [Required(ErrorMessage = "Enter a branch name.")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Branch name must be 2–100 characters.")]
    [Display(Name = "Branch name")]
    public string Name { get; set; } = string.Empty;

    [StringLength(255)]
    [Display(Name = "Description (optional)")]
    public string? Description { get; set; }

    [StringLength(255)]
    [Display(Name = "Address (optional)")]
    public string? Address { get; set; }
}
