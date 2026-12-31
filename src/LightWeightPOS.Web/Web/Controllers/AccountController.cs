using System.Security.Claims;
using LightWeightPOS.Application.Audit;
using LightWeightPOS.Application.Security;
using LightWeightPOS.Application.Settings;
using LightWeightPOS.Domain.Entities;
using LightWeightPOS.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LightWeightPOS.Web.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AccountController : Controller
{
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ICaptchaService _captcha;
    private readonly StoreSettingsService _settings;
    private readonly AuditService _audit;
    private readonly ILogger<AccountController> _logger;

    public AccountController(
        SignInManager<ApplicationUser> signInManager,
        UserManager<ApplicationUser> userManager,
        ICaptchaService captcha,
        StoreSettingsService settings,
        AuditService audit,
        ILogger<AccountController> logger)
    {
        _signInManager = signInManager;
        _userManager = userManager;
        _captcha = captcha;
        _settings = settings;
        _audit = audit;
        _logger = logger;
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToAction("Index", "Home");
        }

        var model = new LoginViewModel { ReturnUrl = returnUrl };
        ApplyNewCaptcha(model);
        return View(model);
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult Captcha()
    {
        var challenge = _captcha.Create();
        return Json(new { id = challenge.Id, image = challenge.ImageDataUrl });
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model, string? returnUrl = null, CancellationToken cancellationToken = default)
    {
        if (!ModelState.IsValid)
        {
            ApplyNewCaptcha(model);
            return View(model);
        }

        var identifier = (model.Email ?? string.Empty).Trim();
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();

        if (!_captcha.Validate(model.CaptchaId, model.CaptchaAnswer))
        {
            _logger.LogWarning("Sign-in blocked: invalid CAPTCHA for {Identifier}.", identifier);
            await _audit.LogAuthEventAsync(
                AuditActions.LoginInvalidCaptcha,
                new AuditActor(null, null, identifier, null, ip),
                "Failure",
                "Invalid or expired CAPTCHA.",
                cancellationToken: cancellationToken);
            ApplyNewCaptcha(model);
            ModelState.AddModelError(nameof(model.CaptchaAnswer), "That verification code was not correct. Enter the new code shown.");
            return View(model);
        }

        // Ensure the runtime password/lockout policy matches the latest saved settings.
        await _settings.GetAsync(cancellationToken);

        var user = await FindUserByIdentifierAsync(identifier, cancellationToken);

        if (user is null || !user.IsActive)
        {
            if (user is not null && !user.IsActive)
            {
                await _audit.LogAuthEventAsync(
                    AuditActions.LoginInactiveUser,
                    BuildActor(user, ip),
                    "Failure",
                    "Account is deactivated.",
                    cancellationToken: cancellationToken);
            }
            else
            {
                await _audit.LogAuthEventAsync(
                    AuditActions.LoginFailed,
                    new AuditActor(null, null, identifier, null, ip),
                    "Failure",
                    "Unknown account.",
                    cancellationToken: cancellationToken);
            }

            ModelState.AddModelError(string.Empty, "Invalid email/phone or password.");
            ApplyNewCaptcha(model);
            return View(model);
        }

        var result = await _signInManager.PasswordSignInAsync(user, model.Password, model.RememberMe, lockoutOnFailure: true);

        if (result.Succeeded)
        {
            _logger.LogInformation("User {UserId} signed in.", user.Id);
            await _audit.LogAuthEventAsync(
                AuditActions.LoginSucceeded,
                BuildActor(user, ip),
                "Success",
                cancellationToken: cancellationToken);

            var target = returnUrl ?? model.ReturnUrl;
            if (!string.IsNullOrWhiteSpace(target) && Url.IsLocalUrl(target))
            {
                return LocalRedirect(target);
            }

            return RedirectToAction("Index", "Home");
        }

        if (result.IsLockedOut)
        {
            _logger.LogWarning("User {UserId} is locked out after repeated failed sign-in attempts.", user.Id);
            await _audit.LogAuthEventAsync(
                AuditActions.LoginLockedOut,
                BuildActor(user, ip),
                "Failure",
                "Account locked out after repeated failed attempts.",
                cancellationToken: cancellationToken);
            ModelState.AddModelError(string.Empty, "This account is temporarily locked after repeated failed attempts. Try again in a few minutes.");
        }
        else
        {
            await _audit.LogAuthEventAsync(
                AuditActions.LoginFailed,
                BuildActor(user, ip),
                "Failure",
                "Incorrect password.",
                cancellationToken: cancellationToken);
            ModelState.AddModelError(string.Empty, "Invalid email/phone or password.");
        }

        ApplyNewCaptcha(model);
        return View(model);
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var name = User.Identity?.Name;
        var roles = User.FindAll(ClaimTypes.Role).Select(c => c.Value).ToArray();
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();

        await _signInManager.SignOutAsync();

        await _audit.LogAuthEventAsync(
            AuditActions.Logout,
            new AuditActor(userId, name, null, roles.FirstOrDefault(), ip),
            "Success",
            cancellationToken: cancellationToken);

        return RedirectToAction(nameof(Login));
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult AccessDenied() => View();

    private void ApplyNewCaptcha(LoginViewModel model)
    {
        var challenge = _captcha.Create();
        // ModelState wins over the model when Razor renders asp-for inputs, so drop the
        // submitted challenge id/answer or the page would pair the new image with the
        // already-consumed id and every retry would fail.
        ModelState.Remove(nameof(model.CaptchaId));
        ModelState.Remove(nameof(model.CaptchaAnswer));
        model.CaptchaId = challenge.Id;
        model.CaptchaImage = challenge.ImageDataUrl;
        model.CaptchaAnswer = string.Empty;
    }

    private async Task<ApplicationUser?> FindUserByIdentifierAsync(string identifier, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(identifier))
        {
            return null;
        }

        if (identifier.Contains('@', StringComparison.Ordinal))
        {
            return await _userManager.FindByEmailAsync(identifier);
        }

        var normalized = NormalizePhone(identifier);
        if (normalized.Length == 0)
        {
            return null;
        }

        var users = await _userManager.Users.AsNoTracking()
            .Where(u => u.PhoneNumber != null && u.PhoneNumber != "")
            .ToListAsync(cancellationToken);

        var match = users.FirstOrDefault(u => NormalizePhone(u.PhoneNumber) == normalized);
        if (match is null)
        {
            return null;
        }

        return await _userManager.FindByIdAsync(match.Id);
    }

    public static string NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return string.Empty;
        }

        return string.Concat(phone.Where(char.IsDigit));
    }

    private static AuditActor BuildActor(ApplicationUser user, string? ip) =>
        new(user.Id, user.FullName, user.Email, null, ip);
}
