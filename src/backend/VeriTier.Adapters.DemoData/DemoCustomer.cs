using VeriTier.Application.CustomerFiles;

namespace VeriTier.Adapters.DemoData;

public enum DemoGroup
{
    Draft,
    Clean,
    PlantedSamePerson,
    PlantedOnlyTheName,
    DeclaredPep,
    InventedCountry,
}

/// <summary>How a planted name differs from the entry it comes from.</summary>
public enum NameVariation
{
    Equal,
    MissingSurname,
    OtherOrder,
    Typo,
    NoAccents,
    OtherName,
}

/// <summary>An invented customer. A class, not a record: a record's <c>ToString()</c> prints every member.</summary>
public sealed class DemoCustomer
{
    /// <summary>What marks a document number as seeded.</summary>
    public const string Prefix = "DEMO";

    /// <summary>From 1, in the order of creation. The output names a customer without a file by it, never by the document.</summary>
    public required int Position { get; init; }

    public required DemoGroup Group { get; init; }

    public required CustomerFileInput Input { get; init; }

    /// <summary>The entry that screening must hit. Null when the customer is not planted.</summary>
    public string? PlantedReference { get; init; }

    public NameVariation? Variation { get; init; }

    public bool IsSubmitted => Group != DemoGroup.Draft;
}
