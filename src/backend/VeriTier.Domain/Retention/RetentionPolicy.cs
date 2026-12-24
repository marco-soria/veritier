using VeriTier.Domain.CustomerFiles;

namespace VeriTier.Domain.Retention;

// Stored and sent by name: renaming a member needs a data migration.
/// <summary>Why a file could be erased.</summary>
public enum ErasureBasis
{
    RejectedPeriodOver,
    ClosedPeriodOver,
    DraftPeriodOver,

    /// <summary>The customer asked for it, and nothing was decided on the file.</summary>
    DraftOnRequest,
}

/// <param name="Status">The files that the period is for.</param>
/// <param name="Days">From the day of the last change of the file, which is its rejection, its closing or the last edit of a draft.</param>
public sealed record RetentionPeriod(ErasureBasis Basis, CustomerFileStatus Status, int Days);

/// <summary>
/// How long the data of a customer is kept (ADR-0022). They are demo values, not legal advice: real rules ask for years. A change of
/// any of them raises <see cref="Version"/>.
/// </summary>
public static class RetentionPolicy
{
    public const int Version = 1;

    /// <summary>A file in any other state is never due.</summary>
    public static IReadOnlyList<RetentionPeriod> Periods { get; } =
    [
        new(ErasureBasis.RejectedPeriodOver, CustomerFileStatus.Rejected, 7),
        new(ErasureBasis.ClosedPeriodOver, CustomerFileStatus.Closed, 7),
        new(ErasureBasis.DraftPeriodOver, CustomerFileStatus.Draft, 30),
    ];
}
