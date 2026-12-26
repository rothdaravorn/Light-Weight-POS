using LightWeightPOS.Web.Helpers;
using System.Security.Claims;
using LightWeightPOS.Application.Common;
using LightWeightPOS.Authorization;
using LightWeightPOS.Domain.Entities;
using LightWeightPOS.Infrastructure.Options;
using LightWeightPOS.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using StoreOptions = LightWeightPOS.Infrastructure.Options.StoreOptions;

namespace LightWeightPOS.Web.Controllers;

[Authorize(Roles = Roles.Administrator)]
public sealed class UsersController : AppController
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly TimeProvider _timeProvider;
    private readonly StoreOptions _storeOptions;

    public UsersController(
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        TimeProvider timeProvider,
        IOptions<StoreOptions> storeOptions)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _timeProvider = timeProvider;
        _storeOptions = storeOptions.Value;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var users = await _userManager.Users.AsNoTracking().OrderBy(u => u.FullName).ToListAsync();
        var timeZone = TimeZoneHelper.Resolve(_storeOptions.TimeZoneId);
        var currentId = CurrentUserId();

        var items = new List<UserListItemViewModel>(users.Count);
        foreach (var user in users)
        {
            var roles = await _userManager.GetRolesAsync(user);
            items.Add(new UserListItemViewModel
            {
                Id = user.Id,
                FullName = user.FullName,
                Email = user.Email ?? user.UserName ?? string.Empty,
                Role = roles.FirstOrDefault() ?? "No role",
                IsActive = user.IsActive,
                CreatedAtLocal = TimeZoneHelper.FormatLocal(user.CreatedAtUtc, timeZone, "dd MMM yyyy"),
                IsSelf = user.Id == currentId
            });
        }

        return View(items);
    }

    [HttpGet]
    public IActionResult Create()
        => View(new UserCreateViewModel { AvailableRoles = Roles.All.ToList(), Role = Roles.Cashier });

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(UserCreateViewModel model)
    {
        model.AvailableRoles = Roles.All.ToList();
        if (!Roles.All.Contains(model.Role, StringComparer.Ordinal))
        {
            ModelState.AddModelError(nameof(model.Role), "Choose a valid role.");
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var email = model.Email.Trim();
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = model.FullName.Trim(),
            IsActive = true,
            CreatedAtUtc = _timeProvider.GetUtcNow().UtcDateTime
        };

        var create = await _userManager.CreateAsync(user, model.Password);
        if (!create.Succeeded)
        {
            AddErrors(create);
            return View(model);
        }

        var addRole = await _userManager.AddToRoleAsync(user, model.Role);
        if (!addRole.Succeeded)
        {
            // Avoid leaving an account with no role behind if role assignment unexpectedly fails.
            await _userManager.DeleteAsync(user);
            AddErrors(addRole);
            return View(model);
        }

        FlashSuccess($"{model.FullName.Trim()} can now sign in as {model.Role}.");
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(string id)
    {
        var user = await _userManager.FindByIdAsync(id);
        if (user is null)
        {
            return NotFound();
        }

        var roles = await _userManager.GetRolesAsync(user);
        return View(new UserEditViewModel
        {
            Id = user.Id,
            Email = user.Email ?? string.Empty,
            IsSelf = user.Id == CurrentUserId(),
            FullName = user.FullName,
            Role = roles.FirstOrDefault() ?? Roles.Cashier,
            IsActive = user.IsActive,
            AvailableRoles = Roles.All.ToList()
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(string id, UserEditViewModel model)
    {
        var user = await _userManager.FindByIdAsync(id);
        if (user is null)
        {
            return NotFound();
        }

        var currentId = CurrentUserId();
        var isSelf = user.Id == currentId;
        var roles = await _userManager.GetRolesAsync(user);
        var currentRole = roles.FirstOrDefault() ?? string.Empty;

        model.Id = user.Id;
        model.Email = user.Email ?? string.Empty;
        model.IsSelf = isSelf;
        model.AvailableRoles = Roles.All.ToList();

        if (!Roles.All.Contains(model.Role, StringComparer.Ordinal))
        {
            ModelState.AddModelError(nameof(model.Role), "Choose a valid role.");
        }

        var roleChanged = !string.Equals(currentRole, model.Role, StringComparison.Ordinal);
        var activeChanged = user.IsActive != model.IsActive;

        if (isSelf && (roleChanged || activeChanged))
        {
            ModelState.AddModelError(string.Empty, "You cannot change your own role or deactivate your own account. Ask another administrator.");
        }

        if (!isSelf && currentRole == Roles.Administrator && (roleChanged || activeChanged))
        {
            var administrators = await _userManager.GetUsersInRoleAsync(Roles.Administrator);
            if (administrators.All(a => a.Id == user.Id || !a.IsActive))
            {
                ModelState.AddModelError(string.Empty, "At least one active administrator must remain.");
            }
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        user.FullName = model.FullName.Trim();
        user.IsActive = model.IsActive;
        var update = await _userManager.UpdateAsync(user);
        if (!update.Succeeded)
        {
            AddErrors(update);
            return View(model);
        }

        var changedSecurityStamp = false;
        if (roleChanged)
        {
            var remove = await _userManager.RemoveFromRolesAsync(user, roles.ToArray());
            if (!remove.Succeeded)
            {
                AddErrors(remove);
                return View(model);
            }

            var add = await _userManager.AddToRoleAsync(user, model.Role);
            if (!add.Succeeded)
            {
                AddErrors(add);
                return View(model);
            }

            changedSecurityStamp = true;
        }

        var passwordChanged = false;
        if (!string.IsNullOrWhiteSpace(model.NewPassword))
        {
            var resetToken = await _userManager.GeneratePasswordResetTokenAsync(user);
            var reset = await _userManager.ResetPasswordAsync(user, resetToken, model.NewPassword);
            if (!reset.Succeeded)
            {
                AddErrors(reset);
                return View(model);
            }

            changedSecurityStamp = true;
            passwordChanged = true;
        }

        if (changedSecurityStamp || activeChanged)
        {
            // Invalidates existing cookies for deactivated users / old roles. Self refresh keeps the current admin signed in.
            var stamp = await _userManager.UpdateSecurityStampAsync(user);
            if (!stamp.Succeeded)
            {
                AddErrors(stamp);
                return View(model);
            }
        }

        if (isSelf)
        {
            await _signInManager.RefreshSignInAsync(user);
        }

        FlashSuccess(passwordChanged
            ? $"{user.FullName}'s profile, access and password were updated."
            : $"{user.FullName}'s profile and access were updated.");
        return RedirectToAction(nameof(Index));
    }

    private string CurrentUserId() => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
}
