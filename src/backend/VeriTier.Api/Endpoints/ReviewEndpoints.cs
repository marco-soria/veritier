using VeriTier.Api.Security;
using VeriTier.Application.Comparisons;
using VeriTier.Application.Reviews;
using VeriTier.Domain;

namespace VeriTier.Api.Endpoints;

/// <summary>Reviews of approved files, and their comparison with a new list (ADR-0021). The cases of a submission are in <see cref="ReviewCaseEndpoints"/>.</summary>
internal static class ReviewEndpoints
{
    private const string Path = "/api/v1/reviews";

    public static void MapReviewEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(Path, async (
                string? status, string? tier, string? order, string? after,
                ListReviewFiles list, CancellationToken cancellationToken) =>
            Answer(await list.ExecuteAsync(
                new ReviewListInput { Status = status, Tier = tier, Order = order, After = after }, cancellationToken)))
            .RequireAuthorization(Policies.SignedIn)
            .WithNoStore();

        // The text of a search is a name, so it is only in a body: a query string stays in histories and logs (ADR-0019).
        endpoints.MapPost(Path + "/search", async (
                ReviewListInput input, ListReviewFiles list, CancellationToken cancellationToken) =>
            Answer(await list.ExecuteAsync(input, cancellationToken)))
            .RequireAuthorization(Policies.SignedIn)
            .WithNoStore();

        endpoints.MapGet(Path + "/screening", async (GetComparisonStatus get, CancellationToken cancellationToken) =>
            TypedResults.Ok(await get.ExecuteAsync(cancellationToken)))
            .RequireAuthorization(Policies.SignedIn)
            .WithNoStore();

        // Whoever can start a review can look for the files that need one. One request compares a few files, and the page repeats it.
        endpoints.MapPost(Path + "/screening", async (
                CompareInput input, HttpContext context, CompareApprovedFiles compare, CancellationToken cancellationToken) =>
            Answer(await compare.ExecuteAsync(TokenClaims.ToActor(context.User), input, cancellationToken)))
            .RequireAuthorization(Policies.StartReviews)
            .WithNoStore();

        endpoints.MapGet(CustomerFileEndpoints.Path + "/{id:guid}/review-options", async Task<IResult> (
                Guid id, HttpContext context, GetReviewOptions get, CancellationToken cancellationToken) =>
            {
                var result = await get.ExecuteAsync(TokenClaims.ToActor(context.User), id, cancellationToken);
                return result.Failure is null ? TypedResults.Ok(OptionsResponse.From(result.Value)) : Problems.From(result.Failure);
            })
            .RequireAuthorization(Policies.SignedIn)
            .WithNoStore();

        endpoints.MapPost(CustomerFileEndpoints.Path + "/{id:guid}/reviews", async (
                Guid id, StartReviewInput input, HttpContext context, StartFileReview start, CancellationToken cancellationToken) =>
            Answer(await start.ExecuteAsync(TokenClaims.ToActor(context.User), id, input, cancellationToken)))
            .RequireAuthorization(Policies.StartReviews)
            .WithNoStore();
    }

    private static IResult Answer<T>(Result<T> result) =>
        result.Failure is null ? TypedResults.Ok(result.Value) : Problems.From(result.Failure);

    /// <param name="Refusal">The code that the command would answer. Null when the user can start a review.</param>
    private sealed record OptionsResponse(
        string? Refusal, IReadOnlyList<string> Reasons, int? DaysUntilDue, bool LeavesItToAnotherReviewer, CurrentReview? Current,
        ListComparison? Comparison)
    {
        public static OptionsResponse From(ReviewOptions options) => new(
            options.Option.Refusal is null ? null : Problems.CodeOf(options.Option.Refusal),
            [.. options.Option.Reasons.Select(reason => reason.ToString())],
            options.DaysUntilDue,
            options.LeavesItToAnotherReviewer,
            options.Current,
            options.Comparison);
    }
}
