using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;

namespace VeriTier.Api.Hosting;

internal static partial class ErrorHandling
{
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
                LogUnhandled(logger, exception.GetType().FullName, TraceId(context));
                context.Abort();
            }
        });
        app.UseExceptionHandler();
        app.UseStatusCodePages();
    }

    private static string TraceId(HttpContext context) => Activity.Current?.Id ?? context.TraceIdentifier;

    // Type and trace id only: an exception message can carry personal data.
    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled exception {ExceptionType} (trace {TraceId})")]
    private static partial void LogUnhandled(ILogger logger, string? exceptionType, string traceId);

    private sealed class UnhandledExceptionHandler(
        IProblemDetailsService problemDetails, ILogger<UnhandledExceptionHandler> logger) : IExceptionHandler
    {
        public async ValueTask<bool> TryHandleAsync(
            HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
        {
            // A body the server refused to read (too large, malformed) is the client's error and keeps its status.
            var status = exception is BadHttpRequestException rejected
                ? rejected.StatusCode
                : StatusCodes.Status500InternalServerError;
            var title = ReasonPhrases.GetReasonPhrase(status);
            if (status == StatusCodes.Status500InternalServerError)
            {
                title = "An unexpected error occurred.";
                LogUnhandled(logger, exception.GetType().FullName, TraceId(httpContext));
            }

            httpContext.Response.StatusCode = status;
            await problemDetails.TryWriteAsync(new ProblemDetailsContext
            {
                HttpContext = httpContext,
                ProblemDetails = new ProblemDetails { Status = status, Title = title },
            });
            return true;
        }
    }
}
