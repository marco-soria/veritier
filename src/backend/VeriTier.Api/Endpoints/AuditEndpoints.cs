using VeriTier.Api.Description;
using VeriTier.Api.Security;
using VeriTier.Application.Audit;
using VeriTier.Domain;

namespace VeriTier.Api.Endpoints;

internal static class AuditEndpoints
{
    private const string Path = "/api/v1/audit";

    public static void MapAuditEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(CustomerFileEndpoints.Path + "/{id:guid}/timeline", async Task<IResult> (
                Guid id, long? after, HttpContext context, GetFileTimeline get, CancellationToken cancellationToken) =>
            {
                var result = await get.ExecuteAsync(TokenClaims.ToActor(context.User), id, after, cancellationToken);
                return result.Failure is null ? TypedResults.Ok(result.Value) : Problems.From(result.Failure);
            })
            .Answers<AuditEntryPage>("Reads what happened to a customer file and its cases, oldest first.")
            .Fails(new CustomerFileNotFound())
            .RequireAuthorization(Policies.SignedIn)
            .WithNoStore();

        endpoints.MapGet(Path + "/entries", async (
                long? after, HttpContext context, ListAuditEntries list, CancellationToken cancellationToken) =>
            TypedResults.Ok(await list.ExecuteAsync(TokenClaims.ToActor(context.User), after, cancellationToken)))
            .Answers<AuditEntryPage>("Reads the whole audit trail, newest first.")
            .RequireAuthorization(Policies.ReadAudit)
            .WithNoStore();

        // A POST because it is work, not because it changes something.
        endpoints.MapPost(Path + "/check", async Task<IResult> (
                KeptHeadInput? kept, CheckAuditTrail check, CancellationToken cancellationToken) =>
            {
                var result = await check.ExecuteAsync(kept, cancellationToken);
                return result.Failure is null ? TypedResults.Ok(result.Value) : Problems.From(result.Failure);
            })
            .Answers<AuditCheckReport>("Compares the audit trail with the rest of the database. It changes nothing.")
            .Fails(new InvalidFields([]), new CheckRunning())
            .RequireAuthorization(Policies.ReadAudit)
            .WithNoStore();
    }
}
