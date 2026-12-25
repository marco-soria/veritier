using System.Reflection;
using VeriTier.Api.Description;

namespace VeriTier.Api.Endpoints;

/// <summary>The commit this build came from, for the deploy check, and nothing else.</summary>
internal static class VersionEndpoint
{
    public const string Path = "/api/v1/version";

    private static readonly string _sha = typeof(VersionEndpoint).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(attribute => attribute.Key == "VeriTierSha").Value!;

    public static void MapVersionEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet(Path, () => TypedResults.Ok(new VersionResponse(_sha)))
            .Answers<VersionResponse>("Says which commit the api was built from.")
            .NeedsNoDatabase()
            .AllowAnonymous()
            .WithNoStore();
}

internal sealed record VersionResponse(string Sha);
