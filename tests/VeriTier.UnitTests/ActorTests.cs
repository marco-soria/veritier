using VeriTier.Domain;

namespace VeriTier.UnitTests;

public sealed class ActorTests
{
    private static readonly Guid _userId = new("00000000-0000-4000-8000-0000000000aa");

    [Fact]
    public void Constructor_NoRoles_IsGuest() => Assert.True(new Actor(_userId, []).IsGuest);

    [Fact]
    public void Constructor_RepeatedRole_KeepsItOnceAndIsNotGuest()
    {
        var actor = new Actor(_userId, [Role.Analyst, Role.Analyst]);

        Assert.Equal([Role.Analyst], actor.Roles);
        Assert.False(actor.IsGuest);
    }

    [Fact]
    public void Constructor_EmptyUserId_Throws() =>
        Assert.Throws<ArgumentException>(() => new Actor(Guid.Empty, [Role.Admin]));
}
