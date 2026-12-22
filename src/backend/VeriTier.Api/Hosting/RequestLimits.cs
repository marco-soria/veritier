using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using VeriTier.Api.Security;

namespace VeriTier.Api.Hosting;

/// <summary>Requests per minute. The values live in <c>appsettings.json</c>; a missing section fails the start.</summary>
internal sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    [Range(1, int.MaxValue)]
    public int SignedInPerMinute { get; set; }

    [Range(1, int.MaxValue)]
    public int AnonymousPerMinute { get; set; }
}

/// <summary>
/// One fixed window per user, or per client address for callers without a usable identity.
/// shortcut: counters live in this process, so N replicas allow N times the limit; share them before scaling out.
/// </summary>
internal static partial class RequestLimits
{
    private const string UserPartition = "user";
    private const string AddressPartition = "address";

    public static void AddRequestLimits(this IHostApplicationBuilder builder)
    {
        builder.Services.AddOptions<RateLimitingOptions>()
            .BindConfiguration(RateLimitingOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = RejectAsync;
        });
        builder.Services.AddOptions<RateLimiterOptions>().Configure<IOptions<RateLimitingOptions>>((options, limits) =>
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, (string Kind, string? Key)>(context =>
            {
                var partition = PartitionFor(context);
                var permits = partition.Kind == UserPartition
                    ? limits.Value.SignedInPerMinute
                    : limits.Value.AnonymousPerMinute;
                return RateLimitPartition.GetFixedWindowLimiter(partition, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = permits,
                    Window = TimeSpan.FromMinutes(1),
                });
            }));
    }

    /// <summary>Whole seconds, rounded up, at least 1.</summary>
    internal static int RetryAfterSeconds(TimeSpan delay) => Math.Max(1, (int)Math.Ceiling(delay.TotalSeconds));

    private static (string Kind, string? Key) PartitionFor(HttpContext context) =>
        TokenClaims.TryGetUserId(context.User, out var userId)
            ? (UserPartition, userId.ToString())
            : (AddressPartition, context.Connection.RemoteIpAddress?.ToString());

    private static async ValueTask RejectAsync(OnRejectedContext rejected, CancellationToken cancellationToken)
    {
        var context = rejected.HttpContext;
        if (rejected.Lease.TryGetMetadata(MetadataName.RetryAfter, out var delay))
        {
            context.Response.Headers.RetryAfter = RetryAfterSeconds(delay).ToString(CultureInfo.InvariantCulture);
        }

        var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(RequestLimits));
        var (kind, _) = PartitionFor(context);
        LogRejected(logger, kind);
        await context.RequestServices.GetRequiredService<IProblemDetailsService>().TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status429TooManyRequests,
                Title = "Too many requests",
            },
        });
    }

    // The kind only: the key is a user id or an address.
    [LoggerMessage(Level = LogLevel.Information, Message = "Request rejected by the rate limit ({PartitionKind} partition)")]
    private static partial void LogRejected(ILogger logger, string partitionKind);
}
