using System.Security.Claims;
using VeriTier.Api.Security;
using VeriTier.Domain;

namespace VeriTier.UnitTests;

public sealed class TokenClaimsTests
{
    private const string UserId = "00000000-0000-4000-8000-0000000000aa";

    public static TheoryData<string[], Role[]> RoleTable => new()
    {
        { ["Analyst"], [Role.Analyst] },
        { ["Reviewer"], [Role.Reviewer] },
        { ["Admin"], [Role.Admin] },
        { ["Admin", "Analyst"], [Role.Analyst, Role.Admin] },
        { ["Analyst", "Auditor"], [Role.Analyst] },
        { ["Auditor"], [] },
        { ["analyst"], [] },
        { ["0"], [] },
        { [], [] },
    };

    [Theory]
    [MemberData(nameof(RoleTable))]
    public void ToActor_RoleClaims_MapsExactNamesOnly(string[] claims, Role[] expected)
    {
        var actor = TokenClaims.ToActor(Principal([("oid", UserId), .. claims.Select(value => ("roles", value))]));

        Assert.Equal(Guid.Parse(UserId), actor.UserId);
        Assert.Equal(expected, actor.Roles.Order());
        Assert.Equal(expected.Length == 0, actor.IsGuest);
    }

    [Theory]
    [InlineData("access_as_user", UserId, true)]
    [InlineData("other access_as_user", UserId, true)]
    [InlineData("access_as_user_admin", UserId, false)]
    [InlineData(null, UserId, false)]
    [InlineData("access_as_user", null, false)]
    [InlineData("access_as_user", "not-a-guid", false)]
    [InlineData("access_as_user", "00000000-0000-0000-0000-000000000000", false)]
    public void IsApiUser_ScopeAndUserId_NeedsBoth(string? scope, string? userId, bool expected)
    {
        var claims = new List<(string, string)>();
        if (scope is not null)
        {
            claims.Add(("scp", scope));
        }

        if (userId is not null)
        {
            claims.Add(("oid", userId));
        }

        Assert.Equal(expected, TokenClaims.IsApiUser(Principal(claims)));
    }

    private static ClaimsPrincipal Principal(IEnumerable<(string Type, string Value)> claims) =>
        new(new ClaimsIdentity(claims.Select(claim => new Claim(claim.Type, claim.Value)), "test"));
}
