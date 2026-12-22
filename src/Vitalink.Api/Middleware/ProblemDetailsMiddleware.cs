using System.Diagnostics;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Vitalink.Application.Common;

namespace Vitalink.Api.Middleware;

/// <summary>
/// One place that turns failures into RFC 7807 ProblemDetails with a stable errorCode.
/// Unexpected exceptions become a generic 500: no exception messages, no stack traces.
/// </summary>
public class ProblemDetailsMiddleware : IMiddleware
{
    private readonly ILogger<ProblemDetailsMiddleware> _logger;

    public ProblemDetailsMiddleware(ILogger<ProblemDetailsMiddleware> logger) => _logger = logger;

    public async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        try
        {
            await next(context);
        }
        catch (ServiceException ex)
        {
            await Write(context, ex.Status, ex.Message, ex.ErrorCode, ex.Errors);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled error {TraceId}", context.TraceIdentifier);
            await Write(context, 500, "An unexpected error occurred", "INTERNAL_ERROR", null);
        }
    }

    private static async Task Write(HttpContext context, int status, string title, string errorCode, IDictionary<string, string[]>? errors)
    {
        if (context.Response.HasStarted) return;
        context.Response.StatusCode = status;
        context.Response.ContentType = "application/problem+json";
        var pd = new ProblemDetails
        {
            Type = "about:blank",
            Title = title,
            Status = status,
            Extensions =
            {
                ["errorCode"] = errorCode,
                ["traceId"] = Activity.Current?.Id ?? context.TraceIdentifier
            }
        };
        if (errors != null) pd.Extensions["errors"] = errors;
        await context.Response.WriteAsync(JsonSerializer.Serialize(pd, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
    }
}
