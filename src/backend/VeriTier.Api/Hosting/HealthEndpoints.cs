using Microsoft.AspNetCore.Diagnostics.HealthChecks;

namespace VeriTier.Api.Hosting;

/// <summary>Status word only, never cached: the framework's default writer and headers.</summary>
internal static class HealthEndpoints
{
    public const string HealthPath = "/health";
    public const string AlivePath = "/alive";

    public static void MapHealthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapHealthChecks(HealthPath).AllowAnonymous().DisableRateLimiting();
        // Runs no check: it answers while the process does, with or without the database.
        endpoints.MapHealthChecks(AlivePath, new HealthCheckOptions { Predicate = _ => false })
            .AllowAnonymous().DisableRateLimiting();
    }
}
