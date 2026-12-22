using VeriTier.Domain;

namespace VeriTier.Application;

/// <summary>Tells the signed-in user what they may do.</summary>
public sealed class GetMyAccess
{
    /// <summary>Roles come back in the order <see cref="Role"/> declares them.</summary>
#pragma warning disable CA1822 // Stateless, but endpoints get every use case from the container.
    public MyAccess Execute(Actor actor)
#pragma warning restore CA1822
    {
        ArgumentNullException.ThrowIfNull(actor);
        return new MyAccess(actor.UserId, [.. actor.Roles.Order()], actor.IsGuest);
    }
}

public sealed record MyAccess(Guid UserId, IReadOnlyList<Role> Roles, bool IsGuest);
