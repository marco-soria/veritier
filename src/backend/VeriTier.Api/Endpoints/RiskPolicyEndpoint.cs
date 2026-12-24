using VeriTier.Api.Description;
using VeriTier.Api.Security;
using VeriTier.Application.RiskScoring;

namespace VeriTier.Api.Endpoints;

internal static class RiskPolicyEndpoint
{
    public const string Path = "/api/v1/risk-policy";

    public static void MapRiskPolicyEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet(Path, (GetRiskPolicy get) => TypedResults.Ok(get.Execute()))
            .Answers<RiskPolicyDetails>("Reads the risk policy: factors, points, tiers and rules.")
            .NeedsNoDatabase()
            .RequireAuthorization(Policies.SignedIn)
            .WithNoStore();
}
