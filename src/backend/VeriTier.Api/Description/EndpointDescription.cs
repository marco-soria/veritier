using VeriTier.Domain;

namespace VeriTier.Api.Description;

/// <summary>The failures that an endpoint can answer. <see cref="ApiDescription"/> gets their status and code from <c>Problems.From</c>.</summary>
internal sealed record EndpointFailures(IReadOnlyList<Failure> Failures);

/// <summary>The class with the names of the query parameters, whose closed lists they share.</summary>
internal sealed record EndpointCriteria(Type Type);

/// <summary>It answers while the database cannot be reached.</summary>
internal sealed record NeedsNoDatabase;

/// <summary>
/// What an endpoint says about itself (ADR-0023). It is only metadata, so an answer that is not declared works all the same; the
/// integration tests compare every answer with it.
/// </summary>
internal static class EndpointDescription
{
    /// <param name="endpoint">The endpoint.</param>
    /// <param name="summary">One sentence.</param>
    /// <param name="status">Of a success.</param>
    public static RouteHandlerBuilder Answers<T>(
        this RouteHandlerBuilder endpoint, string summary, int status = StatusCodes.Status200OK) =>
        endpoint.WithSummary(summary).Produces<T>(status);

    /// <summary>Its own ones. What the pipeline answers for every endpoint is not repeated here.</summary>
    public static RouteHandlerBuilder Fails(this RouteHandlerBuilder endpoint, params Failure[] failures) =>
        endpoint.WithMetadata(new EndpointFailures(failures));

    /// <summary>All others can answer 503.</summary>
    public static RouteHandlerBuilder NeedsNoDatabase(this RouteHandlerBuilder endpoint) =>
        endpoint.WithMetadata(new NeedsNoDatabase());

    public static RouteHandlerBuilder Criteria<T>(this RouteHandlerBuilder endpoint) =>
        endpoint.WithMetadata(new EndpointCriteria(typeof(T)));
}
