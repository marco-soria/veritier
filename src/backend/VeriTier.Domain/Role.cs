namespace VeriTier.Domain;

/// <summary>Working roles. They are additive; a user with none is a guest (ADR-0005).</summary>
public enum Role
{
    Analyst,
    Reviewer,
    Admin,
}
