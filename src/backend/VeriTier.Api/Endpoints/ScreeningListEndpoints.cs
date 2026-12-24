using VeriTier.Api.Description;
using VeriTier.Api.Security;
using VeriTier.Application.Screening;
using VeriTier.Domain;

namespace VeriTier.Api.Endpoints;

internal static class ScreeningListEndpoints
{
    public const string Path = "/api/v1/screening-lists";

    public static void MapScreeningListEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(Path, async (ListScreeningLists list, CancellationToken cancellationToken) =>
            TypedResults.Ok(await list.ExecuteAsync(cancellationToken)))
            .Answers<IReadOnlyList<ScreeningListSummary>>("Lists the published versions of the screening list, newest first.")
            .RequireAuthorization(Policies.SignedIn)
            .WithNoStore();

        endpoints.MapGet(Path + "/{id:guid}/entries", async Task<IResult> (
                Guid id, string? after, ListScreeningEntries list, CancellationToken cancellationToken) =>
            {
                var result = await list.ExecuteAsync(id, after, cancellationToken);
                return result.Failure is null ? TypedResults.Ok(result.Value) : Problems.From(result.Failure);
            })
            .Answers<ScreeningEntryPage>("Reads the entries of a version.")
            .Fails(new InvalidFields([]), new ScreeningListNotFound())
            .RequireAuthorization(Policies.SignedIn)
            .WithNoStore();

        endpoints.MapGet(Path + "/available", async (GetAvailableEdition get, CancellationToken cancellationToken) =>
            TypedResults.Ok(await get.ExecuteAsync(cancellationToken)))
            .Answers<AvailableEdition>("Reads the next edition that can be published.")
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
            .Answers<ScreeningListSummary>("Publishes the available edition as the active version.", StatusCodes.Status201Created)
            .Fails(new InvalidFields([]), new EditionAlreadyPublished(default), new EditionChanged())
            .RequireAuthorization(Policies.PublishScreeningLists)
            .WithNoStore();
    }

    /// <param name="Edition">The one that the user saw.</param>
    private sealed record PublishRequest(string? Edition);
}
