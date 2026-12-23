using VeriTier.Api.Security;
using VeriTier.Application.RiskScoring;

namespace VeriTier.Api.Endpoints;

internal static class RiskPolicyEndpoint
{
    public const string Path = "/api/v1/risk-policy";

    public static void MapRiskPolicyEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet(Path, (GetRiskPolicy get) => TypedResults.Ok(get.Execute()))
            .RequireAuthorization(Policies.SignedIn)
            .WithNoStore();
}
