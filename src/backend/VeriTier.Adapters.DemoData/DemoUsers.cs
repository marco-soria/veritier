using VeriTier.Domain;

namespace VeriTier.Adapters.DemoData;

/// <summary>
/// The two analysts who prepare the demo data. No account has their ids, in Entra or in Development, so everybody else can
/// decide on these files (ADR-0004, ADR-0015).
/// </summary>
public static class DemoUsers
{
    public static Actor Creator { get; } = new(new Guid("00000000-0000-4000-8000-0000000000d1"), [Role.Analyst]);

    public static Actor Submitter { get; } = new(new Guid("00000000-0000-4000-8000-0000000000d2"), [Role.Analyst]);
}
