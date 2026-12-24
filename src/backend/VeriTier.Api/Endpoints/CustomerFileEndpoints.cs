using VeriTier.Api.Description;
using VeriTier.Api.Security;
using VeriTier.Application;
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
            .Answers<CustomerFileDetails>("Creates a customer file as a draft.", StatusCodes.Status201Created)
            .Fails(new InvalidFields([]), new DuplicateDocument(default))
            .RequireAuthorization(Policies.PrepareCustomerFiles)
            .WithNoStore();

        endpoints.MapPut(Path + "/{id:guid}", async (
                Guid id, CustomerFileEdit input, HttpContext context, EditCustomerFile edit, CancellationToken cancellationToken) =>
            Answer(await edit.ExecuteAsync(TokenClaims.ToActor(context.User), id, input, cancellationToken)))
            .Answers<CustomerFileDetails>("Replaces every field of a file that can be edited.")
            .Fails(new InvalidFields([]), new CustomerFileNotFound(), new StaleVersion(), new NotADraft(), new DuplicateDocument(default))
            .RequireAuthorization(Policies.PrepareCustomerFiles)
            .WithNoStore();

        endpoints.MapPost(Path + "/{id:guid}/submission", async (
                Guid id, SubmitRequest request, HttpContext context, SubmitCustomerFile submit, CancellationToken cancellationToken) =>
            Answer(await submit.ExecuteAsync(TokenClaims.ToActor(context.User), id, request.Version, cancellationToken)))
            .Answers<CustomerFileDetails>("Screens a file against the active list, scores it and submits it.")
            .Fails(new InvalidFields([]), new CustomerFileNotFound(), new StaleVersion(), new NotADraft(), new NoScreeningList())
            .RequireAuthorization(Policies.PrepareCustomerFiles)
            .WithNoStore();

        endpoints.MapGet(Path + "/{id:guid}/assessment", async (Guid id, GetAssessment get, CancellationToken cancellationToken) =>
            Answer(await get.ExecuteAsync(id, cancellationToken)))
            .Answers<AssessmentDetails>("Reads why the newest submission of a file has its tier.")
            .Fails(new AssessmentNotFound())
            .RequireAuthorization(Policies.SignedIn)
            .WithNoStore();

        endpoints.MapGet(Path + "/{id:guid}", async (Guid id, GetCustomerFile get, CancellationToken cancellationToken) =>
            Answer(await get.ExecuteAsync(id, cancellationToken)))
            .Answers<CustomerFileDetails>("Reads a customer file.")
            .Fails(new CustomerFileNotFound())
            .RequireAuthorization(Policies.SignedIn)
            .WithNoStore();

        endpoints.MapGet(Path, async (
                string? status, string? tier, string? order, Guid? after,
                ListCustomerFiles list, CancellationToken cancellationToken) =>
            Answer(await list.ExecuteAsync(
                new CustomerFileListInput { Status = status, Tier = tier, Order = order, After = after }, cancellationToken)))
            .Answers<ListPage<CustomerFileListItem>>("Lists customer files.")
            .Criteria<CustomerFileListInput>()
            .Fails(new InvalidFields([]))
            .RequireAuthorization(Policies.SignedIn)
            .WithNoStore();

        // The text of a search is a name, so it is only in a body: a query string stays in histories and logs (ADR-0019).
        endpoints.MapPost(Path + "/search", async (
                CustomerFileListInput input, ListCustomerFiles list, CancellationToken cancellationToken) =>
            Answer(await list.ExecuteAsync(input, cancellationToken)))
            .Answers<ListPage<CustomerFileListItem>>("Finds customer files by name. It changes nothing.")
            .Fails(new InvalidFields([]))
            .RequireAuthorization(Policies.SignedIn)
            .WithNoStore();
    }

    private static IResult Answer<T>(Result<T> result) =>
        result.Failure is null ? TypedResults.Ok(result.Value) : Problems.From(result.Failure);

    /// <param name="Version">The one that the user saw.</param>
    private sealed record SubmitRequest(int? Version);
}
