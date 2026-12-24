using VeriTier.Api.Security;
using VeriTier.Application.Retention;
using VeriTier.Domain;

namespace VeriTier.Api.Endpoints;

/// <summary>The end of a relationship, and the erasure that follows it (ADR-0022).</summary>
internal static class RetentionEndpoints
{
    public static void MapRetentionEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(CustomerFileEndpoints.Path + "/{id:guid}/closure", async (
                Guid id, CloseInput input, HttpContext context, CloseCustomerFile close, CancellationToken cancellationToken) =>
            Answer(await close.ExecuteAsync(TokenClaims.ToActor(context.User), id, input, cancellationToken)))
            .RequireAuthorization(Policies.CloseFiles)
            .WithNoStore();
    }

    private static IResult Answer<T>(Result<T> result) =>
        result.Failure is null ? TypedResults.Ok(result.Value) : Problems.From(result.Failure);
}
