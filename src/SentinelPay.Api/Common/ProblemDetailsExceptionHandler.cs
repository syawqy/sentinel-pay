using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using SentinelPay.Application.Common;

namespace SentinelPay.Api.Common;

/// <summary>
/// Global exception handler: maps domain exceptions to consistent RFC 9457 ProblemDetails.
/// Unknown exceptions fall through to the built-in handler (500 ProblemDetails + logging).
/// </summary>
public sealed class ProblemDetailsExceptionHandler(ILogger<ProblemDetailsExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        ProblemDetails problem = exception switch
        {
            NotFoundException notFound => new()
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Not found",
                Detail = notFound.Message,
                Type = "https://sentinel.syawqy.my.id/problems/not-found",
            },
            ConflictException conflict => new()
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Conflict",
                Detail = conflict.Message,
                Type = "https://sentinel.syawqy.my.id/problems/conflict",
            },
            ValidationException validation => new()
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Validation failed",
                Detail = "One or more request fields are invalid.",
                Type = "https://sentinel.syawqy.my.id/problems/validation",
                Extensions = { ["errors"] = validation.Errors },
            },
            _ => new()
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = "Unexpected error",
                Detail = "An unexpected error occurred; the request was logged.",
                Type = "https://sentinel.syawqy.my.id/problems/unexpected",
            },
        };

        if (exception is not (NotFoundException or ConflictException or ValidationException))
        {
            logger.LogError(exception, "Unhandled exception mapped to ProblemDetails.");
        }

        httpContext.Response.StatusCode = problem.Status ?? StatusCodes.Status500InternalServerError;
        httpContext.Response.ContentType = "application/problem+json";
        await httpContext.Response.WriteAsJsonAsync(problem, cancellationToken);
        return true;
    }
}