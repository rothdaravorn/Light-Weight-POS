using LightWeightPOS.Application.Checkout;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace LightWeightPOS.Web.Filters;

/// <summary>Converts API exceptions into RFC 7807 problem responses without leaking internals.</summary>
public sealed class ApiExceptionFilterAttribute : ExceptionFilterAttribute
{
    private readonly ILogger<ApiExceptionFilterAttribute> _logger;

    public ApiExceptionFilterAttribute(ILogger<ApiExceptionFilterAttribute> logger)
    {
        _logger = logger;
    }

    public override void OnException(ExceptionContext context)
    {
        if (context.Exception is CheckoutValidationException validation)
        {
            var errors = validation.Errors.ToDictionary(e => e.Key, e => e.Value);
            var problem = new ValidationProblemDetails(errors)
            {
                Status = validation.StatusCode,
                Title = "Checkout could not be completed.",
                Detail = validation.Message
            };

            context.Result = new ObjectResult(problem) { StatusCode = validation.StatusCode };
            context.ExceptionHandled = true;
            return;
        }

        if (context.Exception is OperationCanceledException)
        {
            context.Result = new StatusCodeResult(499);
            context.ExceptionHandled = true;
            return;
        }

        _logger.LogError(context.Exception, "Unhandled API error for {Path}.", context.HttpContext.Request.Path);
        var generic = new ProblemDetails
        {
            Status = StatusCodes.Status500InternalServerError,
            Title = "Something went wrong.",
            Detail = "The request could not be completed. Please try again."
        };
        context.Result = new ObjectResult(generic) { StatusCode = StatusCodes.Status500InternalServerError };
        context.ExceptionHandled = true;
    }
}
