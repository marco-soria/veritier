namespace VeriTier.Domain.Screening;

/// <summary>A published copy of one edition of the list. It never changes, so an old screening stays explainable.</summary>
public sealed class ScreeningListVersion
{
    public const int MaxEditionLength = 20;

    /// <summary>With the four decimals that are stored. Each version keeps the threshold it was published with.</summary>
    public const decimal CurrentThreshold = 0.8800m;

    private readonly List<ScreeningEntry> _entries = [];

    private ScreeningListVersion()
    {
    }

    public Guid Id { get; private init; }

    /// <summary>Starts at 1. The version with the highest number is the active one.</summary>
    public int Number { get; private init; }

    /// <summary>The name that the source gives to its content.</summary>
    public string Edition { get; private init; } = null!;

    public DateOnly EditionDate { get; private init; }

    /// <summary>A name with this score or a higher one is a hit.</summary>
    public decimal Threshold { get; private init; }

    public DateTimeOffset PublishedAt { get; private init; }

    public IReadOnlyCollection<ScreeningEntry> Entries => _entries;

    /// <exception cref="InvalidOperationException">The edition is empty or repeats a reference: a fault of the source.</exception>
    public static ScreeningListVersion Publish(
        Guid id, int number, string edition, DateOnly editionDate, IEnumerable<ScreeningEntry> entries, DateTimeOffset now,
        decimal threshold = CurrentThreshold)
    {
        if (string.IsNullOrWhiteSpace(edition) || edition.Length > MaxEditionLength)
        {
            throw new InvalidOperationException("The screening list has an edition name that is not valid.");
        }

        var version = new ScreeningListVersion
        {
            Id = id,
            Number = number,
            Edition = edition,
            EditionDate = editionDate,
            Threshold = threshold,
            PublishedAt = StoredTime.Cut(now),
        };
        version._entries.AddRange(entries);
        if (version._entries.Count == 0)
        {
            throw new InvalidOperationException("The screening list has no entries.");
        }

        if (version._entries.GroupBy(entry => entry.Reference).FirstOrDefault(group => group.Count() > 1) is { } repeated)
        {
            throw new InvalidOperationException($"The screening list has the reference {repeated.Key} more than once.");
        }

        return version;
    }
}
