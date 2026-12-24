using VeriTier.Domain.CustomerFiles;

namespace VeriTier.Application.CustomerFiles;

// Classes, not records: a record's ToString() prints every member, and these hold personal values.

/// <summary>A file as the caller may read it: never the fingerprint.</summary>
public sealed class CustomerFileDetails
{
    public required Guid Id { get; init; }

    public required string Status { get; init; }

    public required int Version { get; init; }

    public required string GivenName { get; init; }

    public required string FamilyName { get; init; }

    public required DateOnly DateOfBirth { get; init; }

    public required string Nationality { get; init; }

    public required string CountryOfResidence { get; init; }

    public required string DocumentType { get; init; }

    public required string DocumentIssuingCountry { get; init; }

    public required string DocumentLast4 { get; init; }

    public required string Occupation { get; init; }

    public required string ExpectedMonthlyVolumeUsd { get; init; }

    public required string SourceOfFunds { get; init; }

    public required bool IsPoliticallyExposed { get; init; }

    /// <summary>Null in a draft, like <see cref="Points"/>.</summary>
    public required string? Tier { get; init; }

    public required int? Points { get; init; }

    /// <summary>Only in an approved file.</summary>
    public required DateOnly? NextReviewOn { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset UpdatedAt { get; init; }

    /// <summary>The answer to a command, from the aggregate it saved.</summary>
    internal static CustomerFileDetails From(CustomerFile file) => new()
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
    };
}

public sealed class CustomerFileListItem
{
    public required Guid Id { get; init; }

    public required string Status { get; init; }

    public required string GivenName { get; init; }

    public required string FamilyName { get; init; }

    /// <summary>Null in a draft, like <see cref="Points"/>.</summary>
    public required string? Tier { get; init; }

    public required int? Points { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset UpdatedAt { get; init; }
}

/// <param name="Items">Newest first.</param>
/// <param name="Next">Pass it as <c>after</c> for the next page; null on the last one.</param>
public sealed class CustomerFilePage(IReadOnlyList<CustomerFileListItem> items, Guid? next)
{
    public IReadOnlyList<CustomerFileListItem> Items { get; } = items;

    public Guid? Next { get; } = next;
}
