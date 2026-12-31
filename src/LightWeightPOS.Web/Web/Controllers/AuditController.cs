using LightWeightPOS.Application.Audit;
using LightWeightPOS.Application.Common;
using LightWeightPOS.Authorization;
using LightWeightPOS.Domain.Entities;
using LightWeightPOS.Infrastructure.Options;
using LightWeightPOS.Web.Helpers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace LightWeightPOS.Web.Controllers;

[Authorize(Roles = Roles.Administrator)]
public sealed class AuditController : AppController
{
    private readonly AuditService _audit;
    private readonly StoreOptions _storeOptions;

    public AuditController(AuditService audit, IOptions<StoreOptions> storeOptions)
    {
        _audit = audit;
        _storeOptions = storeOptions.Value;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? category, int page = 1, CancellationToken cancellationToken = default)
    {
        var paged = await _audit.GetPagedAsync(
            page: page < 1 ? 1 : page,
            pageSize: 40,
            category: string.IsNullOrWhiteSpace(category) ? null : category.Trim(),
            cancellationToken: cancellationToken);

        ViewData["Category"] = category;
        ViewData["TimeZoneId"] = _storeOptions.TimeZoneId;
        return View(paged);
    }
}
