using System.Data.Common;
using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using VeriTier.Adapters.Persistence;

namespace VeriTier.Api.Hosting;

internal static partial class ErrorHandling
{
    /// <summary>The database cannot be reached now.</summary>
    public const string Unavailable = "unavailable";

    /// <summary>A database that is started again is back within a second or two.</summary>
    private const string RetryAfterSeconds = "2";

    public static void AddErrorHandling(this IHostApplicationBuilder builder)
    {
        builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
        {
            context.ProblemDetails.Extensions["traceId"] = TraceId(context.HttpContext);
            // A 400 without a code of its own comes from the framework: it could not read the body or a parameter.
            if (context.ProblemDetails.Status == StatusCodes.Status400BadRequest)
            {
                context.ProblemDetails.Extensions.TryAdd("code", "malformed_request");
            }
        });
        builder.Services.AddExceptionHandler<UnhandledExceptionHandler>();
    }

    public static void UseErrorHandling(this WebApplication app)
    {
        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(ErrorHandling));

        // Once a response has started the exception handler rethrows, and Kestrel would log the whole exception.
        app.Use(async (context, next) =>
        {
            try
            {
                await next(context);
            }
            catch (Exception exception) when (context.Response.HasStarted)
            {
                LogUnhandled(logger, TypeOf(exception), TraceId(context));
                context.Abort();
            }
        });
        app.UseExceptionHandler();
        app.UseStatusCodePages();
    }

    private static string TraceId(HttpContext context) => Activity.Current?.Id ?? context.TraceIdentifier;

    // The cause too, because the outer type of a refused statement is always the same.
    private static string TypeOf(Exception exception) => exception.GetBaseException() is DbException { SqlState: { } state } cause
        ? $"{exception.GetType().FullName} ({cause.GetType().Name} {state})"
        : exception.GetType().FullName!;

    // Type and trace id only: an exception message can carry personal data.
    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled exception {ExceptionType} (trace {TraceId})")]
    private static partial void LogUnhandled(ILogger logger, string exceptionType, string traceId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The database is not available: {Reason} (trace {TraceId})")]
    private static partial void LogUnavailable(ILogger logger, OutageReason reason, string traceId);

    private sealed class UnhandledExceptionHandler(
        IProblemDetailsService problemDetails, ILogger<UnhandledExceptionHandler> logger) : IExceptionHandler
    {
        public async ValueTask<bool> TryHandleAsync(
            HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
        {
            if (DatabaseOutage.Find(exception) is { } reason)
            {
                LogUnavailable(logger, reason, TraceId(httpContext));
                httpContext.Response.Headers.RetryAfter = RetryAfterSeconds;
                await WriteAsync(httpContext, new ProblemDetails
                {
                    Status = StatusCodes.Status503ServiceUnavailable,
                    Title = "VeriTier is not available now.",
                    Extensions = { ["code"] = Unavailable },
                });
                return true;
            }

            // A body the server refused to read (too large, malformed) is the client's error and keeps its status.
            var status = exception is BadHttpRequestException rejected
                ? rejected.StatusCode
                : StatusCodes.Status500InternalServerError;
            var title = ReasonPhrases.GetReasonPhrase(status);
            if (status == StatusCodes.Status500InternalServerError)
            {
                title = "An unexpected error occurred.";
                LogUnhandled(logger, TypeOf(exception), TraceId(httpContext));
            }

            await WriteAsync(httpContext, new ProblemDetails { Status = status, Title = title });
            return true;
        }

        private async Task WriteAsync(HttpContext httpContext, ProblemDetails problem)
        {
            httpContext.Response.StatusCode = problem.Status!.Value;
            await problemDetails.TryWriteAsync(new ProblemDetailsContext { HttpContext = httpContext, ProblemDetails = problem });
        }
    }
}
