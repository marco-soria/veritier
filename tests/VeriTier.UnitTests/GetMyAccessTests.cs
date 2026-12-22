using VeriTier.Application;
using VeriTier.Domain;

namespace VeriTier.UnitTests;

public sealed class GetMyAccessTests
{
    private static readonly Guid _userId = new("00000000-0000-4000-8000-0000000000aa");

    [Fact]
    public void Execute_SeveralRoles_ReturnsThemInFixedOrder()
    {
        var access = new GetMyAccess().Execute(new Actor(_userId, [Role.Admin, Role.Analyst, Role.Reviewer]));

        Assert.Equal(_userId, access.UserId);
        Assert.Equal([Role.Analyst, Role.Reviewer, Role.Admin], access.Roles);
        Assert.False(access.IsGuest);
    }

    [Fact]
    public void Execute_NoRoles_ReturnsGuest()
    {
        var access = new GetMyAccess().Execute(new Actor(_userId, []));

        Assert.Empty(access.Roles);
        Assert.True(access.IsGuest);
    }
}
