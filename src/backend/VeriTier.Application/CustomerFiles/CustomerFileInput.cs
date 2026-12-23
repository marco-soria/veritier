using VeriTier.Domain;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Screening;

namespace VeriTier.Application.CustomerFiles;

// Classes, not records: a record's ToString() prints every member, and these hold personal values.

/// <summary>What the caller sent. Dates and closed-list values are text, so that a bad one gets its own field code.</summary>
public class CustomerFileInput
{
    public string? GivenName { get; init; }

    public string? FamilyName { get; init; }

    public string? DateOfBirth { get; init; }

    public string? Nationality { get; init; }

    public string? CountryOfResidence { get; init; }

    public string? DocumentType { get; init; }

    public string? DocumentIssuingCountry { get; init; }

    /// <summary>Null in an edit keeps the stored document.</summary>
    public string? DocumentNumber { get; init; }

    public string? Occupation { get; init; }

    public string? ExpectedMonthlyVolumeUsd { get; init; }

    public string? SourceOfFunds { get; init; }

    public bool? IsPoliticallyExposed { get; init; }
}

public sealed class CustomerFileEdit : CustomerFileInput
{
    /// <summary>The version the caller saw.</summary>
    public int? Version { get; init; }
}

/// <summary>The input after validation. Reports every invalid field at once.</summary>
internal sealed class ValidatedInput
{
    // The names the caller uses in the request body.
    public const string DocumentNumberField = "documentNumber";
    public const string VersionField = "version";

    private const string GivenNameField = "givenName";
    private const string FamilyNameField = "familyName";

    public required PersonalDetails Person { get; init; }

    public required DocumentType DocumentType { get; init; }

    public required Country IssuingCountry { get; init; }

    public required DocumentNumber? DocumentNumber { get; init; }

    public required DeclaredRiskData Risk { get; init; }

    /// <summary>The names together have no letter that screening can compare, so either one can be corrected.</summary>
    public static InvalidFields NothingToCompare() => new(
        [new FieldError(GivenNameField, FieldCodes.Invalid), new FieldError(FamilyNameField, FieldCodes.Invalid)]);

    public static Result<ValidatedInput> From(CustomerFileInput input, DateTimeOffset now)
    {
        var errors = new List<FieldError>();
        var today = DateOnly.FromDateTime(now.UtcDateTime);

        var givenName = Take(PersonName.Parse(GivenNameField, input.GivenName));
        var familyName = Take(PersonName.Parse(FamilyNameField, input.FamilyName));
        if (givenName is not null && familyName is not null && !CustomerScreening.CanCompare(givenName, familyName))
        {
            errors.AddRange(NothingToCompare().Errors);
        }

        var dateOfBirth = Take(Domain.CustomerFiles.DateOfBirth.Parse("dateOfBirth", input.DateOfBirth, today));
        var nationality = Take(Country.Parse("nationality", input.Nationality));
        var residence = Take(Country.Parse("countryOfResidence", input.CountryOfResidence));
        var documentType = Take(ClosedList.Parse<DocumentType>("documentType", input.DocumentType));
        var issuingCountry = Take(Country.Parse("documentIssuingCountry", input.DocumentIssuingCountry));
        var edit = input as CustomerFileEdit;
        var number = edit is not null && input.DocumentNumber is null
            ? null
            : Take(Domain.CustomerFiles.DocumentNumber.Parse(DocumentNumberField, input.DocumentNumber));
        var occupation = Take(ClosedList.Parse<Occupation>("occupation", input.Occupation));
        var volume = Take(ClosedList.Parse<MonthlyVolume>("expectedMonthlyVolumeUsd", input.ExpectedMonthlyVolumeUsd));
        var funds = Take(ClosedList.Parse<SourceOfFunds>("sourceOfFunds", input.SourceOfFunds));
        if (input.IsPoliticallyExposed is null)
        {
            errors.Add(new FieldError("isPoliticallyExposed", FieldCodes.Required));
        }

        if (edit is { Version: null })
        {
            errors.Add(new FieldError(VersionField, FieldCodes.Required));
        }

        if (errors.Count > 0)
        {
            return new InvalidFields(errors);
        }

        return new ValidatedInput
        {
            Person = new PersonalDetails(givenName!, familyName!, dateOfBirth, nationality!, residence!),
            DocumentType = documentType,
            IssuingCountry = issuingCountry!,
            DocumentNumber = number,
            Risk = new DeclaredRiskData(occupation, volume, funds, input.IsPoliticallyExposed!.Value),
        };

        T? Take<T>(Result<T> result)
        {
            if (result.Failure is null)
            {
                return result.Value;
            }

            errors.AddRange(((InvalidFields)result.Failure).Errors);
            return default;
        }
    }
}
