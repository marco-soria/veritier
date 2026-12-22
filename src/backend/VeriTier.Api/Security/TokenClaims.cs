using System.Security.Claims;
using VeriTier.Domain;

namespace VeriTier.Api.Security;

/// <summary>The only class that reads token claims (ADR-0005). The rest of the application sees an <see cref="Actor"/>.</summary>
internal static class TokenClaims
{
    public const string UserIdClaim = "oid";
    public const string ScopeClaim = "scp";
    public const string RolesClaim = "roles";
    public const string RequiredScope = "access_as_user";

    /// <summary>A user's token: application tokens carry roles but no scope.</summary>
    public static bool IsApiUser(ClaimsPrincipal principal) =>
        principal.FindAll(ScopeClaim).Any(claim => claim.Value.Split(' ').Contains(RequiredScope))
        && TryGetUserId(principal, out _);

    public static bool TryGetUserId(ClaimsPrincipal principal, out Guid userId) =>
        Guid.TryParseExact(principal.FindFirst(UserIdClaim)?.Value, "D", out userId) && userId != Guid.Empty;

    /// <summary>Call it only behind <see cref="Policies.SignedIn"/>, which guarantees the user id.</summary>
    public static Actor ToActor(ClaimsPrincipal principal) =>
        TryGetUserId(principal, out var userId)
            ? new Actor(userId, principal.FindAll(RolesClaim).Select(claim => ToRole(claim.Value)).OfType<Role>())
            : throw new InvalidOperationException("The token has no usable user id.");

    // Exact names; anything else, including numbers and other casing, is ignored.
    private static Role? ToRole(string value) => value switch
    {
        nameof(Role.Analyst) => Role.Analyst,
        nameof(Role.Reviewer) => Role.Reviewer,
        nameof(Role.Admin) => Role.Admin,
        _ => null,
    };
}
