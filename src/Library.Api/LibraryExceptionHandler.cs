using Library.Shared;
using Microsoft.AspNetCore.Diagnostics;

namespace Library.Api;

/// <summary>Turns expected domain failures into RFC 7807 problem responses, in one place.</summary>
internal sealed class LibraryExceptionHandler(IProblemDetailsService problemDetails, ILogger<LibraryExceptionHandler> logger)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var (status, title, code) = exception switch
        {
            NotFoundException => (StatusCodes.Status404NotFound, "Resource not found", "not_found"),
            ValidationException => (StatusCodes.Status400BadRequest, "Validation failed", "validation"),
            BusinessRuleException rule => (StatusCodes.Status409Conflict, "Business rule violated", rule.Code),
            BadHttpRequestException => (StatusCodes.Status400BadRequest, "Bad request", "bad_request"),
            _ => (0, string.Empty, string.Empty),
        };

        if (status == 0)
            return false; // unexpected: let the default handler log it and return 500

        logger.LogInformation("Request rejected with {Code}: {Message}", code, exception.Message);
        httpContext.Response.StatusCode = status;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails =
            {
                Status = status,
                Title = title,
                Detail = exception.Message,
                Extensions = { ["code"] = code },
            },
        });
    }
}
