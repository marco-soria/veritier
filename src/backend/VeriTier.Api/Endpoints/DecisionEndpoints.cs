using VeriTier.Api.Description;
using VeriTier.Api.Security;
using VeriTier.Application;
using VeriTier.Application.CustomerFiles;
using VeriTier.Application.Decisions;
using VeriTier.Domain;
using VeriTier.Domain.Decisions;

namespace VeriTier.Api.Endpoints;

internal static class DecisionEndpoints
{
    private const string Path = "/api/v1/decisions";

    public static void MapDecisionEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(Path, async (
                string? state, string? tier, string? ending, string? order, string? after,
                HttpContext context, ListDecisionFiles list, CancellationToken cancellationToken) =>
            Answer(await list.ExecuteAsync(
                TokenClaims.ToActor(context.User),
                new DecisionListInput { State = state, Tier = tier, Ending = ending, Order = order, After = after },
                cancellationToken)))
            .Answers<ListPage<DecisionFileItem>>("Lists the files that wait for a decision or have one.")
            .Criteria<DecisionListInput>()
            .Fails(new InvalidFields([]))
            .RequireAuthorization(Policies.SignedIn)
            .WithNoStore();

        // The text of a search is a name, so it is only in a body: a query string stays in histories and logs (ADR-0019).
        endpoints.MapPost(Path + "/search", async (
                DecisionListInput input, HttpContext context, ListDecisionFiles list, CancellationToken cancellationToken) =>
            Answer(await list.ExecuteAsync(TokenClaims.ToActor(context.User), input, cancellationToken)))
            .Answers<ListPage<DecisionFileItem>>("Finds files that wait for a decision or have one by name. It changes nothing.")
            .Fails(new InvalidFields([]))
            .RequireAuthorization(Policies.SignedIn)
            .WithNoStore();

        endpoints.MapGet(CustomerFileEndpoints.Path + "/{id:guid}/decision-options", async Task<IResult> (
                Guid id, HttpContext context, GetDecisionOptions get, CancellationToken cancellationToken) =>
            {
                var result = await get.ExecuteAsync(TokenClaims.ToActor(context.User), id, cancellationToken);
                return result.Failure is null
                    ? TypedResults.Ok(new DecisionOptionsResponse([.. result.Value.Items.Select(DecisionOptionResponse.From)]))
                    : Problems.From(result.Failure);
            })
            .Answers<DecisionOptionsResponse>("Says which decisions the caller can take on a file, and why not the others.")
            .Fails(new CustomerFileNotFound())
            .RequireAuthorization(Policies.SignedIn)
            .WithNoStore();

        endpoints.MapGet(CustomerFileEndpoints.Path + "/{id:guid}/decisions", async (
                Guid id, HttpContext context, ListDecisions list, CancellationToken cancellationToken) =>
            Answer(await list.ExecuteAsync(TokenClaims.ToActor(context.User), id, cancellationToken)))
            .Answers<DecisionList>("Reads every decision on a file, newest first.")
            .Fails(new CustomerFileNotFound())
            .RequireAuthorization(Policies.SignedIn)
            .WithNoStore();

        endpoints.MapPost(CustomerFileEndpoints.Path + "/{id:guid}/decisions", async (
                Guid id, DecisionInput input, HttpContext context, DecideOnCustomerFile decide, CancellationToken cancellationToken) =>
            Answer(await decide.ExecuteAsync(TokenClaims.ToActor(context.User), id, input, cancellationToken)))
            .Answers<CustomerFileDetails>("Approves a file, rejects it or asks for information.")
            .Fails(
                new InvalidFields([]), new CustomerFileNotFound(), new StaleVersion(), new NotSubmitted(), new CaseNotFinished(),
                new SanctionsMatch(), new PreparedByYou(), new WorkedByYou(), new NeedsReviewer())
            .RequireAuthorization(Policies.DecideFiles)
            .WithNoStore();
    }

    private static IResult Answer<T>(Result<T> result) =>
        result.Failure is null ? TypedResults.Ok(result.Value) : Problems.From(result.Failure);

    internal sealed record DecisionOptionsResponse(IReadOnlyList<DecisionOptionResponse> Options);

    /// <param name="Refusal">The code that the command would answer. Null when the user can take this decision.</param>
    internal sealed record DecisionOptionResponse(
        string Kind, string? Refusal, IReadOnlyList<string> Reasons, bool NeedsStatement, DateOnly? NextReviewOn)
    {
        public static DecisionOptionResponse From(DecisionOption option) => new(
            option.Kind.ToString(),
            option.Refusal is null ? null : Problems.CodeOf(option.Refusal),
            [.. option.Reasons.Select(reason => reason.ToString())],
            option.NeedsStatement,
            option.NextReviewOn);
    }
}
