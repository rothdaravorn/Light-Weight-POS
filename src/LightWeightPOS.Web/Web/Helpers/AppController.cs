using System.Globalization;
using LightWeightPOS.Application.Common;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace LightWeightPOS.Web.Helpers;

public abstract class AppController : Controller
{
    protected void AddErrors(OperationResult result)
    {
        foreach (var (key, messages) in result.Errors)
        {
            foreach (var message in messages)
            {
                ModelState.AddModelError(key, message);
            }
        }
    }

    protected void AddErrors(IdentityResult result)
    {
        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(string.Empty, error.Description);
        }
    }

    protected void FlashSuccess(string message) => TempData["Success"] = message;
    protected void FlashError(string message) => TempData["Error"] = message;
}

/// <summary>View model for the shared pagination partial.</summary>
public sealed class PagerViewModel
{
    public int Page { get; init; }
    public int TotalPages { get; init; }
    public int TotalItems { get; init; }
    public string Action { get; init; } = "Index";
    public string? Controller { get; init; }
    public Dictionary<string, string?> RouteValues { get; init; } = [];

    public Dictionary<string, string> RouteValuesFor(int page)
    {
        var values = new Dictionary<string, string>();
        foreach (var (key, value) in RouteValues)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                values[key] = value;
            }
        }

        values["page"] = page.ToString(CultureInfo.InvariantCulture);
        return values;
    }
}
