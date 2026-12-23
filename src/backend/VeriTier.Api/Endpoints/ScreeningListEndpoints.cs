using VeriTier.Api.Security;
using VeriTier.Application.Screening;

namespace VeriTier.Api.Endpoints;

internal static class ScreeningListEndpoints
{
    public const string Path = "/api/v1/screening-lists";

    public static void MapScreeningListEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(Path, async (ListScreeningLists list, CancellationToken cancellationToken) =>
            TypedResults.Ok(await list.ExecuteAsync(cancellationToken)))
            .RequireAuthorization(Policies.SignedIn)
            .WithNoStore();

        endpoints.MapGet(Path + "/{id:guid}/entries", async Task<IResult> (
                Guid id, string? after, ListScreeningEntries list, CancellationToken cancellationToken) =>
            {
                var result = await list.ExecuteAsync(id, after, cancellationToken);
                return result.Failure is null ? TypedResults.Ok(result.Value) : Problems.From(result.Failure);
            })
            .RequireAuthorization(Policies.SignedIn)
            .WithNoStore();

        endpoints.MapGet(Path + "/available", async (GetAvailableEdition get, CancellationToken cancellationToken) =>
            TypedResults.Ok(await get.ExecuteAsync(cancellationToken)))
            .RequireAuthorization(Policies.PublishScreeningLists)
            .WithNoStore();

        endpoints.MapPost(Path, async Task<IResult> (
                PublishRequest request, HttpContext context, PublishScreeningList publish, CancellationToken cancellationToken) =>
            {
                var result = await publish.ExecuteAsync(
                    TokenClaims.ToActor(context.User), request.Edition, cancellationToken);
                return result.Failure is null
                    ? TypedResults.Created($"{Path}/{result.Value.Id}/entries", result.Value)
                    : Problems.From(result.Failure);
            })
            .RequireAuthorization(Policies.PublishScreeningLists)
            .WithNoStore();
    }

    /// <param name="Edition">The one that the user saw.</param>
    private sealed record PublishRequest(string? Edition);
}
