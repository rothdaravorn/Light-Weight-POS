using System.ComponentModel.DataAnnotations;

namespace LightWeightPOS.Web.ViewModels;

public sealed class UserListItemViewModel
{
    public string Id { get; init; } = string.Empty;
    public string FullName { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public string Phone { get; init; } = string.Empty;
    public string Role { get; init; } = string.Empty;
    public bool IsActive { get; init; }
    public string CreatedAtLocal { get; init; } = string.Empty;
    public bool IsSelf { get; init; }
}

public sealed class UserCreateViewModel
{
    [Required(ErrorMessage = "Enter the team member's full name.")]
    [StringLength(100)]
    [Display(Name = "Full name")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Enter an email address.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [StringLength(120)]
    [Display(Name = "Email address")]
    public string Email { get; set; } = string.Empty;

    [StringLength(25)]
    [RegularExpression(@"^[0-9+ ()-]*$", ErrorMessage = "Use digits, spaces, +, -, ( or ) only.")]
    [Display(Name = "Phone number (optional)")]
    public string? Phone { get; set; }

    [Required(ErrorMessage = "Choose a role.")]
    [Display(Name = "Role")]
    public string Role { get; set; } = string.Empty;

    [Required(ErrorMessage = "Enter an initial password.")]
    [StringLength(100, ErrorMessage = "Password must be 100 characters or fewer.")]
    [DataType(DataType.Password)]
    [Display(Name = "Initial password")]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "Confirm the password.")]
    [DataType(DataType.Password)]
    [Compare(nameof(Password), ErrorMessage = "The passwords do not match.")]
    [Display(Name = "Confirm password")]
    public string ConfirmPassword { get; set; } = string.Empty;

    public IReadOnlyList<string> AvailableRoles { get; set; } = [];
}

public sealed class UserEditViewModel
{
    public string Id { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public bool IsSelf { get; set; }

    [Required(ErrorMessage = "Enter the team member's full name.")]
    [StringLength(100)]
    [Display(Name = "Full name")]
    public string FullName { get; set; } = string.Empty;

    [StringLength(25)]
    [RegularExpression(@"^[0-9+ ()-]*$", ErrorMessage = "Use digits, spaces, +, -, ( or ) only.")]
    [Display(Name = "Phone number (optional)")]
    public string? Phone { get; set; }

    [Required(ErrorMessage = "Choose a role.")]
    [Display(Name = "Role")]
    public string Role { get; set; } = string.Empty;

    [Display(Name = "Account is active")]
    public bool IsActive { get; set; } = true;

    [StringLength(100, ErrorMessage = "Password must be 100 characters or fewer.")]
    [DataType(DataType.Password)]
    [Display(Name = "New password (optional)")]
    public string? NewPassword { get; set; }

    public IReadOnlyList<string> AvailableRoles { get; set; } = [];
}
