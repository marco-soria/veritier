using VeriTier.Domain.Screening;

namespace VeriTier.Application.Screening;

/// <summary>Where the list comes from.</summary>
public interface IScreeningListSource
{
    /// <summary>Oldest first, and never empty.</summary>
    Task<IReadOnlyList<SourceEdition>> GetEditionsAsync(CancellationToken cancellationToken);
}

/// <summary>Adds whole versions. They are saved by <see cref="IUnitOfWork"/> and never change.</summary>
public interface IScreeningListRepository
{
    Task<Guid?> FindIdByEditionAsync(string edition, CancellationToken cancellationToken);

    /// <summary>0 before the first version.</summary>
    Task<int> GetLastNumberAsync(CancellationToken cancellationToken);

    /// <summary>The newest version with its entries, or null before the first one. Only for reading.</summary>
    Task<ScreeningListVersion?> FindActiveAsync(CancellationToken cancellationToken);

    /// <summary>A version with its entries. Only for reading.</summary>
    Task<ScreeningListVersion?> FindAsync(Guid id, CancellationToken cancellationToken);

    void Add(ScreeningListVersion list);
}

public interface IScreeningListQueries
{
    /// <summary>Newest first.</summary>
    Task<IReadOnlyList<ScreeningListSummary>> ListAsync(CancellationToken cancellationToken);

    Task<ScreeningListSummary?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>By reference, starting after <paramref name="after"/> or at the first entry.</summary>
    Task<IReadOnlyList<ScreeningEntryItem>> ListEntriesAsync(
        Guid id, string? after, int count, CancellationToken cancellationToken);
}
