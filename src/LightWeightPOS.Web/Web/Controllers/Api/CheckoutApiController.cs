using System.Security.Claims;
using LightWeightPOS.Application.Checkout;
using LightWeightPOS.Authorization;
using LightWeightPOS.Web.Helpers;
using LightWeightPOS.Web.Filters;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LightWeightPOS.Web.Controllers.Api;

[ApiController]
[Authorize]
[Route("api/checkout")]
[AutoValidateAntiforgeryToken]
[TypeFilter(typeof(ApiExceptionFilterAttribute))]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CheckoutApiController : ControllerBase
{
    private readonly CheckoutService _checkout;

    public CheckoutApiController(CheckoutService checkout)
    {
        _checkout = checkout;
    }

    private bool CanApplyDiscount => User.IsInRole(Roles.Manager) || User.IsInRole(Roles.Administrator);

    [HttpPost("quote")]
    public async Task<ActionResult<CheckoutQuote>> Quote([FromBody] CheckoutQuoteRequest request, CancellationToken cancellationToken)
    {
        var quote = await _checkout.QuoteAsync(request, CanApplyDiscount, cancellationToken);
        return Ok(quote);
    }

    [HttpPost("qr-preview")]
    public async Task<ActionResult<QrPreviewResponse>> QrPreview([FromBody] QrPreviewRequest request, CancellationToken cancellationToken)
    {
        var preview = await _checkout.PreviewQrAsync(request, CanApplyDiscount, cancellationToken);
        return Ok(preview);
    }

    [HttpPost("complete")]
    public async Task<ActionResult<CompletedSaleResponse>> Complete([FromBody] CheckoutCompleteRequest request, CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized();
        }

        var completed = await _checkout.CompleteAsync(request, userId, CanApplyDiscount, cancellationToken);
        return Ok(completed);
    }
}
