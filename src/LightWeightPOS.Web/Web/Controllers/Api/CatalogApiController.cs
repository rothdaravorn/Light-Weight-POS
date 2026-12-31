using LightWeightPOS.Application.Catalog;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LightWeightPOS.Web.Controllers.Api;

[ApiController]
[Authorize]
[Route("api/catalog")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CatalogApiController : ControllerBase
{
    private readonly CatalogService _catalog;

    public CatalogApiController(CatalogService catalog)
    {
        _catalog = catalog;
    }

    [HttpGet]
    public async Task<ActionResult<CatalogResponse>> Get([FromQuery] string? search, [FromQuery] int? categoryId, [FromQuery] long? branchId, CancellationToken cancellationToken)
    {
        var response = await _catalog.GetAsync(search, categoryId, branchId, cancellationToken);
        return Ok(response);
    }
}
