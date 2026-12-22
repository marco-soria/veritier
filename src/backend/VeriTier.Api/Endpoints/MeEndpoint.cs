using VeriTier.Api.Security;
using VeriTier.Application;

namespace VeriTier.Api.Endpoints;

internal static class MeEndpoint
{
    public const string Path = "/api/v1/me";

    public static void MapMeEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet(Path, (HttpContext context, GetMyAccess getMyAccess) =>
            {
                var access = getMyAccess.Execute(TokenClaims.ToActor(context.User));
                return TypedResults.Ok(new MeResponse(
                    access.UserId, [.. access.Roles.Select(role => role.ToString())], access.IsGuest));
            })
            .RequireAuthorization(Policies.SignedIn)
            .WithNoStore();
}

internal sealed record MeResponse(Guid UserId, string[] Roles, bool IsGuest);
