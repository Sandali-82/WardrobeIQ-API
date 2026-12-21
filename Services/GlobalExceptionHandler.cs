using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace WardrobeApi.Services;

public sealed class GlobalExceptionHandler : IExceptionHandler
{
    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(
        ILogger<GlobalExceptionHandler> logger)
    {
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (httpContext.Response.HasStarted)
            return false;

        _logger.LogError(
            "Unhandled exception. TraceId: {TraceId}, ExceptionType: {ExceptionType}",
            httpContext.TraceIdentifier,
            exception.GetType().Name);

        httpContext.Response.StatusCode =
            StatusCodes.Status500InternalServerError;

        await httpContext.Response.WriteAsJsonAsync(
            new
            {
                message = "An unexpected error occurred. Please try again later.",
                traceId = httpContext.TraceIdentifier
            },
            cancellationToken: cancellationToken);

        return true;
    }
}
