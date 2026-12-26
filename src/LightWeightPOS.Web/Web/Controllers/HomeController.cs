using LightWeightPOS.Authorization;
using LightWeightPOS.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LightWeightPOS.Web.Controllers;

[Authorize]
public sealed class HomeController : Controller
{
    public IActionResult Index()
    {
        if (User.IsInRole(Roles.Manager) || User.IsInRole(Roles.Administrator))
        {
            return RedirectToAction("Index", "Reports");
        }

        return RedirectToAction("Index", "Checkout");
    }

    [AllowAnonymous]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult Error()
        => View("Error", new ErrorViewModel
        {
            StatusCode = 500,
            Title = "Something went wrong",
            Message = "We could not finish that request. Nothing was charged. Please try again or contact an administrator."
        });

    [AllowAnonymous]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public new IActionResult StatusCode(int id)
    {
        // Re-executed by UseStatusCodePagesWithReExecute("/Home/StatusCode/{0}") through the default
        // route, so the status code arrives in the {id} route value.
        var code = id;
        var model = code switch
        {
            404 => new ErrorViewModel
            {
                StatusCode = 404,
                Title = "We couldn't find that page",
                Message = "The page may have been moved, or the link may be out of date."
            },
            403 => new ErrorViewModel
            {
                StatusCode = 403,
                Title = "You don't have access to that",
                Message = "Your role does not include this area. If you think this is a mistake, ask an administrator."
            },
            _ => new ErrorViewModel
            {
                StatusCode = code,
                Title = "That request didn't work",
                Message = "Please go back and try again."
            }
        };

        return View("Error", model);
    }
}
