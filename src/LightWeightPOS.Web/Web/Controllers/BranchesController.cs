using LightWeightPOS.Application.Audit;
using LightWeightPOS.Application.Branches;
using LightWeightPOS.Authorization;
using LightWeightPOS.Web.Helpers;
using LightWeightPOS.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LightWeightPOS.Web.Controllers;

[Authorize(Roles = Roles.Administrator)]
public sealed class BranchesController : AppController
{
    private readonly BranchService _branches;

    public BranchesController(BranchService branches)
    {
        _branches = branches;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var branches = await _branches.GetAllAsync(cancellationToken);
        return View(new BranchIndexViewModel { Branches = branches });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(BranchIndexViewModel model, CancellationToken cancellationToken)
    {
        var input = model.NewBranch;
        if (!ModelState.IsValid)
        {
            model.Branches = await _branches.GetAllAsync(cancellationToken);
            return View(nameof(Index), model);
        }

        var result = await _branches.CreateAsync(input.Name, input.Description, input.Address, BuildActor(), cancellationToken);
        if (!result.Succeeded)
        {
            foreach (var (key, messages) in result.Errors)
            {
                foreach (var message in messages)
                {
                    ModelState.AddModelError($"NewBranch.{key}", message);
                }
            }
            model.Branches = await _branches.GetAllAsync(cancellationToken);
            return View(nameof(Index), model);
        }

        FlashSuccess($"Branch \"{input.Name.Trim()}\" was added.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleActive(long id, CancellationToken cancellationToken)
    {
        var result = await _branches.ToggleActiveAsync(id, BuildActor(), cancellationToken);
        if (result.Succeeded)
        {
            FlashSuccess(result.Value ? "Branch reactivated." : "Branch deactivated.");
        }
        else
        {
            FlashError(string.Join(" ", result.Errors.Values.SelectMany(v => v)));
        }

        return RedirectToAction(nameof(Index));
    }

    private AuditActor BuildActor() => new(
        User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value,
        User.Identity?.Name,
        User.Identity?.Name,
        Roles.Administrator,
        HttpContext.Connection.RemoteIpAddress?.ToString());
}
