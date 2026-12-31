using System.ComponentModel.DataAnnotations;

namespace LightWeightPOS.Web.ViewModels;

public sealed class LoginViewModel
{
    [Required(ErrorMessage = "Enter your email address or phone number.")]
    [StringLength(120)]
    [Display(Name = "Email or phone number")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Enter your password.")]
    [DataType(DataType.Password)]
    [StringLength(100)]
    public string Password { get; set; } = string.Empty;

    [StringLength(12)]
    [Display(Name = "Verification code")]
    public string CaptchaAnswer { get; set; } = string.Empty;

    public string CaptchaId { get; set; } = string.Empty;
    public string CaptchaImage { get; set; } = string.Empty;

    [Display(Name = "Keep me signed in on this device")]
    public bool RememberMe { get; set; }

    public string? ReturnUrl { get; set; }
}
