using VeriTier.Api.Description;
using VeriTier.Api.Security;
using VeriTier.Application;
using VeriTier.Application.Cases;
using VeriTier.Domain;

namespace VeriTier.Api.Endpoints;

internal static class ReviewCaseEndpoints
{
    private const string Path = "/api/v1/cases";

    public static void MapReviewCaseEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(Path, async (
                string? status, string? tier, string? hits, string? order, Guid? after,
                ListReviewCases list, CancellationToken cancellationToken) =>
            Answer(await list.ExecuteAsync(
                new ReviewCaseListInput { Status = status, Tier = tier, Hits = hits, Order = order, After = after },
                cancellationToken)))
            .Answers<ListPage<ReviewCaseListItem>>("Lists review cases.")
            .Criteria<ReviewCaseListInput>()
            .Fails(new InvalidFields([]))
            .RequireAuthorization(Policies.SignedIn)
            .WithNoStore();

        // The text of a search is a name, so it is only in a body: a query string stays in histories and logs (ADR-0019).
        endpoints.MapPost(Path + "/search", async (
                ReviewCaseListInput input, ListReviewCases list, CancellationToken cancellationToken) =>
            Answer(await list.ExecuteAsync(input, cancellationToken)))
            .Answers<ListPage<ReviewCaseListItem>>("Finds review cases by the name of the customer. It changes nothing.")
            .Fails(new InvalidFields([]))
            .RequireAuthorization(Policies.SignedIn)
            .WithNoStore();

        endpoints.MapGet(Path + "/{id:guid}", async (
                Guid id, HttpContext context, GetReviewCase get, CancellationToken cancellationToken) =>
            Answer(await get.ExecuteAsync(TokenClaims.ToActor(context.User), id, cancellationToken)))
            .Answers<ReviewCaseDetails>("Reads a case with the customer and each hit side by side.")
            .Fails(new CaseNotFound())
            .RequireAuthorization(Policies.SignedIn)
            .WithNoStore();

        endpoints.MapGet(CustomerFileEndpoints.Path + "/{id:guid}/case", async (
                Guid id, GetCaseOfCustomerFile get, CancellationToken cancellationToken) =>
            Answer(await get.ExecuteAsync(id, cancellationToken)))
            .Answers<ReviewCaseListItem>("Reads the newest case of a customer file.")
            .Fails(new CaseNotFound())
            .RequireAuthorization(Policies.SignedIn)
            .WithNoStore();

        endpoints.MapPost(Path + "/{id:guid}/start", async (
                Guid id, StartRequest request, HttpContext context, StartReviewCase start, CancellationToken cancellationToken) =>
            Answer(await start.ExecuteAsync(TokenClaims.ToActor(context.User), id, request.Version, cancellationToken)))
            .Answers<ReviewCaseState>("Starts the work on an open case.")
            .Fails(new InvalidFields([]), new CaseNotFound(), new StaleVersion(), new CaseNotOpen())
            .RequireAuthorization(Policies.WorkCases)
            .WithNoStore();

        endpoints.MapPost(Path + "/{id:guid}/findings", async (
                Guid id, FindingsInput input, HttpContext context, FinishReviewCase finish, CancellationToken cancellationToken) =>
            Answer(await finish.ExecuteAsync(TokenClaims.ToActor(context.User), id, input, cancellationToken)))
            .Answers<ReviewCaseState>("Finishes a case with a finding for every hit.")
            .Fails(new InvalidFields([]), new CaseNotFound(), new StaleVersion(), new CaseNotInProgress())
            .RequireAuthorization(Policies.WorkCases)
            .WithNoStore();
    }

    private static IResult Answer<T>(Result<T> result) =>
        result.Failure is null ? TypedResults.Ok(result.Value) : Problems.From(result.Failure);

    /// <param name="Version">The one that the user saw.</param>
    private sealed record StartRequest(int? Version);
}
