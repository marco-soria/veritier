using VeriTier.Api.Endpoints;

namespace VeriTier.Api.Security;

internal static class DevelopmentSignIn
{
    public const string Path = "/dev/token";

    /// <summary>Maps the endpoint only when the development issuer is registered: Development without an authority.</summary>
    public static void MapDevelopmentSignIn(this WebApplication app)
    {
        if (!app.Environment.IsDevelopment() || app.Services.GetService<DevelopmentTokenIssuer>() is not { } issuer)
        {
            return;
        }

        app.MapPost(Path, IResult (DevelopmentSignInRequest request, TimeProvider clock) =>
                issuer.Issue(request.User, clock.GetUtcNow()) is { } token
                    ? TypedResults.Ok(token)
                    : TypedResults.Problem(
                        title: "The user is not a development identity.", statusCode: StatusCodes.Status400BadRequest))
            .AllowAnonymous()
            // It is not part of the api, and no other environment has it.
            .ExcludeFromDescription()
            .WithNoStore();
    }
}

internal sealed record DevelopmentSignInRequest(string? User);
