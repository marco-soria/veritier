using VeriTier.Api.Security;
using VeriTier.Application.CustomerFiles;
using VeriTier.Application.Retention;
using VeriTier.Domain;

namespace VeriTier.Api.Endpoints;

/// <summary>The end of a relationship, and the erasure that follows it (ADR-0022).</summary>
internal static class RetentionEndpoints
{
    private const string Path = "/api/v1/retention";

    public static void MapRetentionEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(CustomerFileEndpoints.Path + "/{id:guid}/closure", async (
                Guid id, CloseInput input, HttpContext context, CloseCustomerFile close, CancellationToken cancellationToken) =>
            Answer(await close.ExecuteAsync(TokenClaims.ToActor(context.User), id, input, cancellationToken)))
            .RequireAuthorization(Policies.CloseFiles)
            .WithNoStore();

        endpoints.MapGet(Path, async (GetRetention get, CancellationToken cancellationToken) =>
            TypedResults.Ok(await get.ExecuteAsync(cancellationToken)))
            .RequireAuthorization(Policies.RunRetention)
            .WithNoStore();

        // One request erases a few files, and the page repeats it.
        endpoints.MapPost(Path + "/erasures", async (
                EraseDueInput input, HttpContext context, EraseCustomerFiles erase, CancellationToken cancellationToken) =>
            Answer(await erase.EraseDueAsync(TokenClaims.ToActor(context.User), input, cancellationToken)))
            .RequireAuthorization(Policies.RunRetention)
            .WithNoStore();

        endpoints.MapPost(CustomerFileEndpoints.Path + "/{id:guid}/erasure", async (
                Guid id, EraseOnRequestInput input, HttpContext context, EraseCustomerFiles erase, GetCustomerFile get,
                CancellationToken cancellationToken) =>
            {
                var result = await erase.EraseOnRequestAsync(TokenClaims.ToActor(context.User), id, input, cancellationToken);
                return result.Failure is null ? Answer(await get.ExecuteAsync(id, cancellationToken)) : Problems.From(result.Failure);
            })
            .RequireAuthorization(Policies.RunRetention)
            .WithNoStore();
    }

    private static IResult Answer<T>(Result<T> result) =>
        result.Failure is null ? TypedResults.Ok(result.Value) : Problems.From(result.Failure);
}
