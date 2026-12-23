using Microsoft.AspNetCore.Http.HttpResults;
using VeriTier.Api.Security;
using VeriTier.Application.CustomerFiles;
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
                    : Problem(result.Failure);
            })
            .RequireAuthorization(Policies.PrepareCustomerFiles)
            .WithNoStore();

        endpoints.MapPut(Path + "/{id:guid}", async (
                Guid id, CustomerFileEdit input, HttpContext context, EditCustomerFile edit, CancellationToken cancellationToken) =>
            Answer(await edit.ExecuteAsync(TokenClaims.ToActor(context.User), id, input, cancellationToken)))
            .RequireAuthorization(Policies.PrepareCustomerFiles)
            .WithNoStore();

        endpoints.MapGet(Path + "/{id:guid}", async (Guid id, GetCustomerFile get, CancellationToken cancellationToken) =>
            Answer(await get.ExecuteAsync(id, cancellationToken)))
            .RequireAuthorization(Policies.SignedIn)
            .WithNoStore();

        endpoints.MapGet(Path, async (Guid? after, ListCustomerFiles list, CancellationToken cancellationToken) =>
            TypedResults.Ok(await list.ExecuteAsync(after, cancellationToken)))
            .RequireAuthorization(Policies.SignedIn)
            .WithNoStore();
    }

    private static IResult Answer(Result<CustomerFileDetails> result) =>
        result.Failure is null ? TypedResults.Ok(result.Value) : Problem(result.Failure);

    // Codes and ids only: a failure never repeats a submitted value.
    private static ProblemHttpResult Problem(Failure failure) => failure switch
    {
        InvalidFields invalid => Problem(
            StatusCodes.Status400BadRequest, "Some fields are not valid.", "invalid_fields", ("errors", invalid.Errors)),
        CustomerFileNotFound => Problem(StatusCodes.Status404NotFound, "The customer file does not exist.", "customer_file_not_found"),
        StaleVersion => Problem(
            StatusCodes.Status409Conflict, "The customer file changed since it was read.", "stale_version"),
        DuplicateDocument duplicate => Problem(
            StatusCodes.Status409Conflict,
            "Another customer file has this document.",
            "duplicate_document",
            ("existingId", duplicate.ExistingId)),
        _ => throw new InvalidOperationException($"No response for the failure {failure.GetType().Name}."),
    };

    private static ProblemHttpResult Problem(int status, string title, string code, params (string Key, object? Value)[] extensions) =>
        TypedResults.Problem(statusCode: status, title: title, extensions:
            [new("code", code), .. extensions.Select(item => KeyValuePair.Create(item.Key, item.Value))]);
}
