namespace VeriTier.Domain.CustomerFiles;

// Stored and sent by name: renaming a member needs a data migration.
public enum CustomerFileStatus
{
    Draft,
    Submitted,

    /// <summary>Sent back to be corrected and submitted again.</summary>
    InformationRequested,
    Approved,
    Rejected,

    /// <summary>An approved file that somebody checks again. It can be edited and submitted like one that was sent back.</summary>
    InReview,

    /// <summary>The relationship ended. Final: only the erasure follows (ADR-0022).</summary>
    Closed,

    /// <summary>The personal and declared data is gone, and every row that described the person. Final (ADR-0022).</summary>
    Erased,
}

public enum DocumentType
{
    Passport,
    NationalId,
    ResidencePermit,
}

public enum Occupation
{
    Salaried,
    PublicSector,
    SelfEmployed,
    BusinessOwner,
    CashIntensiveTrade,
    Student,
    Retired,
    NotEmployed,
}

/// <summary>In US dollars.</summary>
public enum MonthlyVolume
{
    Under1000,
    From1000To4999,
    From5000To19999,
    From20000,
}

public enum SourceOfFunds
{
    Salary,
    BusinessIncome,
    Savings,
    Investments,
    Pension,
    FamilySupport,
    Inheritance,
    PropertySale,
}

public static class ClosedList
{
    /// <summary>Exact names only; numbers and other casing are invalid.</summary>
    public static Result<T> Parse<T>(string field, string? text)
        where T : struct, Enum
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return new InvalidFields(field, FieldCodes.Required);
        }

        return Enum.GetNames<T>().Contains(text) ? Enum.Parse<T>(text) : new InvalidFields(field, FieldCodes.Invalid);
    }
}
