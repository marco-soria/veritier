using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Retention;

namespace VeriTier.Application.CustomerFiles;

// Classes, not records: a record's ToString() prints every member, and these hold personal values.

/// <summary>A file as the caller may read it: never the fingerprint. An erased one has no personal or declared value, tier, points or date.</summary>
public sealed class CustomerFileDetails
{
    public required Guid Id { get; init; }

    public required string Status { get; init; }

    public required int Version { get; init; }

    public required string? GivenName { get; init; }

    public required string? FamilyName { get; init; }

    public required DateOnly? DateOfBirth { get; init; }

    public required string? Nationality { get; init; }

    public required string? CountryOfResidence { get; init; }

    public required string? DocumentType { get; init; }

    public required string? DocumentIssuingCountry { get; init; }

    public required string? DocumentLast4 { get; init; }

    public required string? Occupation { get; init; }

    public required string? ExpectedMonthlyVolumeUsd { get; init; }

    public required string? SourceOfFunds { get; init; }

    public required bool? IsPoliticallyExposed { get; init; }

    /// <summary>Null in a draft, like <see cref="Points"/>.</summary>
    public required string? Tier { get; init; }

    public required int? Points { get; init; }

    /// <summary>Of the newest decision when that was an approval, also while the file is reviewed and submitted again.</summary>
    public required DateOnly? NextReviewOn { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset UpdatedAt { get; init; }

    /// <summary>The first day on which the file can be erased, in UTC. Null in a state without a period.</summary>
    public DateOnly? ErasableOn => ErasureRule.DueOn(Enum.Parse<CustomerFileStatus>(Status), UpdatedAt);

    /// <summary>Only of a closed file: the erasure removes it.</summary>
    public required ClosingItem? Closing { get; init; }

    /// <summary>Only of an erased file.</summary>
    public required ErasureItem? Erasure { get; init; }

    /// <summary>The answer to a command, from the aggregate it saved, which is never an erased file.</summary>
    internal static CustomerFileDetails From(CustomerFile file, FileClosure? closure = null) => new()
    {
        Id = file.Id,
        Status = file.Status.ToString(),
        Version = file.Version,
        GivenName = file.Person.GivenName.Value,
        FamilyName = file.Person.FamilyName.Value,
        DateOfBirth = file.Person.DateOfBirth,
        Nationality = file.Person.Nationality.Code,
        CountryOfResidence = file.Person.CountryOfResidence.Code,
        DocumentType = file.Document.Type.ToString(),
        DocumentIssuingCountry = file.Document.IssuingCountry.Code,
        DocumentLast4 = file.Document.Last4,
        Occupation = file.Risk.Occupation.ToString(),
        ExpectedMonthlyVolumeUsd = file.Risk.ExpectedMonthlyVolume.ToString(),
        SourceOfFunds = file.Risk.SourceOfFunds.ToString(),
        IsPoliticallyExposed = file.Risk.IsPoliticallyExposed,
        Tier = file.Tier?.ToString(),
        Points = file.Points,
        NextReviewOn = file.NextReviewOn,
        CreatedAt = file.CreatedAt,
        UpdatedAt = file.UpdatedAt,
        Closing = closure is null ? null : new ClosingItem(closure.Reason.ToString(), closure.ClosedAt),
        Erasure = null,
    };
}

public sealed class ClosingItem(string reason, DateTimeOffset closedAt)
{
    public string Reason { get; } = reason;

    public DateTimeOffset ClosedAt { get; } = closedAt;
}

public sealed class ErasureItem(string basis, DateTimeOffset erasedAt)
{
    public string Basis { get; } = basis;

    public DateTimeOffset ErasedAt { get; } = erasedAt;
}

/// <summary>An erased file has no name, tier or points.</summary>
public sealed class CustomerFileListItem
{
    public required Guid Id { get; init; }

    public required string Status { get; init; }

    public required string? GivenName { get; init; }

    public required string? FamilyName { get; init; }

    /// <summary>Null in a draft, like <see cref="Points"/>.</summary>
    public required string? Tier { get; init; }

    public required int? Points { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset UpdatedAt { get; init; }
}
