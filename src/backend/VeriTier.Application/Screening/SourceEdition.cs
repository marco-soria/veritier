namespace VeriTier.Application.Screening;

// Classes, not records: a record's ToString() prints every member, and these hold names.

/// <summary>An edition as the source gives it. Domain checks it when it is published.</summary>
public sealed class SourceEdition
{
    public required string Edition { get; init; }

    public required DateOnly Date { get; init; }

    public required IReadOnlyList<SourceEntry> Entries { get; init; }
}

public sealed class SourceEntry
{
    public required string Reference { get; init; }

    public required string Kind { get; init; }

    public required string Name { get; init; }

    public required IReadOnlyList<string> OtherNames { get; init; }

    /// <summary>yyyy-MM-dd, or null when it is not known.</summary>
    public required string? DateOfBirth { get; init; }

    public required IReadOnlyList<string> Nationalities { get; init; }
}
