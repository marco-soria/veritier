using VeriTier.Api.Security;
using VeriTier.Application.CustomerFiles;
using VeriTier.Application.RiskScoring;
using VeriTier.Domain;

namespace VeriTier.Api.Endpoints;

internal static class CustomerFileEndpoints
{
    public const string Path = "/api/v1/customer-files";

    public static void MapCustomerFileEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(Path, async Task<IResult> (
                CustomerFileInput input, HttpContext context, CreateCustomerFile create, CancellationToken cancellationToken) =>
            {
                var result = await create.ExecuteAsync(TokenClaims.ToActor(context.User), input, cancellationToken);
                return result.Failure is null
                    ? TypedResults.Created($"{Path}/{result.Value.Id}", result.Value)
                    : Problems.From(result.Failure);
            })
            .RequireAuthorization(Policies.PrepareCustomerFiles)
            .WithNoStore();

        endpoints.MapPut(Path + "/{id:guid}", async (
                Guid id, CustomerFileEdit input, HttpContext context, EditCustomerFile edit, CancellationToken cancellationToken) =>
            Answer(await edit.ExecuteAsync(TokenClaims.ToActor(context.User), id, input, cancellationToken)))
            .RequireAuthorization(Policies.PrepareCustomerFiles)
            .WithNoStore();

        endpoints.MapPost(Path + "/{id:guid}/submission", async (
                Guid id, SubmitRequest request, HttpContext context, SubmitCustomerFile submit, CancellationToken cancellationToken) =>
            Answer(await submit.ExecuteAsync(TokenClaims.ToActor(context.User), id, request.Version, cancellationToken)))
            .RequireAuthorization(Policies.PrepareCustomerFiles)
            .WithNoStore();

        endpoints.MapGet(Path + "/{id:guid}/assessment", async (Guid id, GetAssessment get, CancellationToken cancellationToken) =>
            Answer(await get.ExecuteAsync(id, cancellationToken)))
            .RequireAuthorization(Policies.SignedIn)
            .WithNoStore();

        endpoints.MapGet(Path + "/{id:guid}", async (Guid id, GetCustomerFile get, CancellationToken cancellationToken) =>
            Answer(await get.ExecuteAsync(id, cancellationToken)))
            .RequireAuthorization(Policies.SignedIn)
            .WithNoStore();

        endpoints.MapGet(Path, async (
                string? status, string? tier, string? order, Guid? after,
                ListCustomerFiles list, CancellationToken cancellationToken) =>
            Answer(await list.ExecuteAsync(
                new CustomerFileListInput { Status = status, Tier = tier, Order = order, After = after }, cancellationToken)))
            .RequireAuthorization(Policies.SignedIn)
            .WithNoStore();

        // The text of a search is a name, so it is only in a body: a query string stays in histories and logs (ADR-0019).
        endpoints.MapPost(Path + "/search", async (
                CustomerFileListInput input, ListCustomerFiles list, CancellationToken cancellationToken) =>
            Answer(await list.ExecuteAsync(input, cancellationToken)))
            .RequireAuthorization(Policies.SignedIn)
            .WithNoStore();
    }

    private static IResult Answer<T>(Result<T> result) =>
        result.Failure is null ? TypedResults.Ok(result.Value) : Problems.From(result.Failure);

    /// <param name="Version">The one that the user saw.</param>
    private sealed record SubmitRequest(int? Version);
}
