using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics;

namespace TradeTrack.Api.Contracts;

/// <summary>An expected error the user should see, e.g. "Start a personal session before adding a trade.".</summary>
public class ApiError(int status, string message, DateTime? retryAt = null) : Exception(message)
{
    public int Status { get; } = status;
    public DateTime? RetryAt { get; } = retryAt;

    public static ApiError BadRequest(string message) => new(StatusCodes.Status400BadRequest, message);
    public static ApiError NotFound(string message) => new(StatusCodes.Status404NotFound, message);
    public static ApiError Conflict(string message) => new(StatusCodes.Status409Conflict, message);
}

/// <summary>Turns every exception into the JSON shape the app reads: { "error": "message" }.</summary>
public class ApiErrorHandler(ILogger<ApiErrorHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        var (status, message, retryAt) = exception switch
        {
            ApiError api => (api.Status, api.Message, api.RetryAt),
            BadHttpRequestException bad => (StatusCodes.Status400BadRequest, "Invalid request body.", (DateTime?)null),
            JsonException => (StatusCodes.Status400BadRequest, "Invalid request body.", (DateTime?)null),
            _ => (StatusCodes.Status500InternalServerError, "Server error. Please try again.", (DateTime?)null),
        };
        // Expected errors (ApiError, e.g. "AI is not configured") are one-line warnings; only real bugs get a stack trace.
        if (exception is ApiError) logger.LogWarning("{Status} {Method} {Path}: {Message}", status, context.Request.Method, context.Request.Path, message);
        else if (status >= 500) logger.LogError(exception, "Unhandled server error");
        context.Response.StatusCode = status;
        if (retryAt is not null)
        {
            var seconds = Math.Max(1, (int)Math.Ceiling((retryAt.Value - DateTime.UtcNow).TotalSeconds));
            context.Response.Headers.RetryAfter = seconds.ToString();
        }
        await context.Response.WriteAsJsonAsync(new { error = message }, cancellationToken);
        return true;
    }
}
