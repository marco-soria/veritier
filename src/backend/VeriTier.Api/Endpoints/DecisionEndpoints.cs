using VeriTier.Api.Security;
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
            .RequireAuthorization(Policies.SignedIn)
            .WithNoStore();

        // The text of a search is a name, so it is only in a body: a query string stays in histories and logs (ADR-0019).
        endpoints.MapPost(Path + "/search", async (
                DecisionListInput input, HttpContext context, ListDecisionFiles list, CancellationToken cancellationToken) =>
            Answer(await list.ExecuteAsync(TokenClaims.ToActor(context.User), input, cancellationToken)))
            .RequireAuthorization(Policies.SignedIn)
            .WithNoStore();

        endpoints.MapGet(CustomerFileEndpoints.Path + "/{id:guid}/decision-options", async Task<IResult> (
                Guid id, HttpContext context, GetDecisionOptions get, CancellationToken cancellationToken) =>
            {
                var result = await get.ExecuteAsync(TokenClaims.ToActor(context.User), id, cancellationToken);
                return result.Failure is null
                    ? TypedResults.Ok(new OptionsResponse([.. result.Value.Items.Select(OptionResponse.From)]))
                    : Problems.From(result.Failure);
            })
            .RequireAuthorization(Policies.SignedIn)
            .WithNoStore();

        endpoints.MapGet(CustomerFileEndpoints.Path + "/{id:guid}/decisions", async (
                Guid id, HttpContext context, ListDecisions list, CancellationToken cancellationToken) =>
            Answer(await list.ExecuteAsync(TokenClaims.ToActor(context.User), id, cancellationToken)))
            .RequireAuthorization(Policies.SignedIn)
            .WithNoStore();

        endpoints.MapPost(CustomerFileEndpoints.Path + "/{id:guid}/decisions", async (
                Guid id, DecisionInput input, HttpContext context, DecideOnCustomerFile decide, CancellationToken cancellationToken) =>
            Answer(await decide.ExecuteAsync(TokenClaims.ToActor(context.User), id, input, cancellationToken)))
            .RequireAuthorization(Policies.DecideFiles)
            .WithNoStore();
    }

    private static IResult Answer<T>(Result<T> result) =>
        result.Failure is null ? TypedResults.Ok(result.Value) : Problems.From(result.Failure);

    private sealed record OptionsResponse(IReadOnlyList<OptionResponse> Options);

    /// <param name="Refusal">The code that the command would answer. Null when the user can take this decision.</param>
    private sealed record OptionResponse(
        string Kind, string? Refusal, IReadOnlyList<string> Reasons, bool NeedsStatement, DateOnly? NextReviewOn)
    {
        public static OptionResponse From(DecisionOption option) => new(
            option.Kind.ToString(),
            option.Refusal is null ? null : Problems.CodeOf(option.Refusal),
            [.. option.Reasons.Select(reason => reason.ToString())],
            option.NeedsStatement,
            option.NextReviewOn);
    }
}
