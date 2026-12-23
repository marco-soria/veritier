using VeriTier.Domain.Screening;

namespace VeriTier.Application.Screening;

// Classes, not records: a record's ToString() prints every member, and the entries hold names.

public sealed class ScreeningListSummary
{
    public required Guid Id { get; init; }

    public required int Number { get; init; }

    public required string Edition { get; init; }

    public required DateOnly EditionDate { get; init; }

    public required int EntryCount { get; init; }

    public required decimal Threshold { get; init; }

    public required DateTimeOffset PublishedAt { get; init; }

    /// <summary>The answer to a command, from the aggregate it saved.</summary>
    internal static ScreeningListSummary From(ScreeningListVersion list) => new()
    {
        Id = list.Id,
        Number = list.Number,
        Edition = list.Edition,
        EditionDate = list.EditionDate,
        EntryCount = list.Entries.Count,
        Threshold = list.Threshold,
        PublishedAt = list.PublishedAt,
    };
}

public sealed class ScreeningEntryItem
{
    public required string Reference { get; init; }

    public required string Kind { get; init; }

    public required string Name { get; init; }

    public required IReadOnlyList<string> OtherNames { get; init; }

    public required DateOnly? DateOfBirth { get; init; }

    public required IReadOnlyList<string> Nationalities { get; init; }
}

/// <param name="list">The version that the entries belong to.</param>
/// <param name="items">By reference.</param>
/// <param name="next">Pass it as <c>after</c> for the next page; null on the last one.</param>
public sealed class ScreeningEntryPage(ScreeningListSummary list, IReadOnlyList<ScreeningEntryItem> items, string? next)
{
    public ScreeningListSummary List { get; } = list;

    public IReadOnlyList<ScreeningEntryItem> Items { get; } = items;

    public string? Next { get; } = next;
}

public sealed class AvailableEdition
{
    public required string Edition { get; init; }

    public required DateOnly Date { get; init; }

    public required int EntryCount { get; init; }

    public required bool IsPublished { get; init; }
}
