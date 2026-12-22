namespace VeriTier.Domain;

/// <summary>The signed-in user a rule is checked against, known only by object id (ADR-0004, ADR-0005).</summary>
public sealed class Actor
{
    public Actor(Guid userId, IEnumerable<Role> roles)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("The user id must not be empty.", nameof(userId));
        }

        UserId = userId;
        Roles = new HashSet<Role>(roles);
    }

    public Guid UserId { get; }

    public IReadOnlySet<Role> Roles { get; }

    public bool IsGuest => Roles.Count == 0;
}
