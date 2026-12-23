using System.Globalization;
using VeriTier.Domain;
using VeriTier.Domain.CustomerFiles;

namespace VeriTier.UnitTests.CustomerFiles;

public sealed class FieldRuleTests
{
    [Theory]
    [InlineData("  Zyxwina ", "Zyxwina")]
    [InlineData("Ana Mari\u0301a", "Ana Mar\u00eda")]
    [InlineData("O'Test-Person Jr.", "O'Test-Person Jr.")]
    [InlineData("D\u2019Synth", "D\u2019Synth")]
    [InlineData("\u0928\u093F\u0924\u093F\u0928", "\u0928\u093F\u0924\u093F\u0928")]
    [InlineData("\U0001E900\U0001E922", "\U0001E900\U0001E922")]
    [InlineData("X", "X")]
    public void PersonName_Allowed_IsTrimmedAndComposed(string text, string expected) =>
        Assert.Equal(expected, PersonName.Parse("name", text).Value.Value);

    [Theory]
    [InlineData(null, FieldCodes.Required)]
    [InlineData("", FieldCodes.Required)]
    [InlineData(" \t", FieldCodes.Required)]
    [InlineData("Synth3tic", FieldCodes.Invalid)]
    [InlineData("Syn\tthetic", FieldCodes.Invalid)]
    [InlineData("Syn\0thetic", FieldCodes.Invalid)]
    [InlineData("Synthetic\u200B", FieldCodes.Invalid)]
    [InlineData("<Synthetic>", FieldCodes.Invalid)]
    [InlineData("-.'", FieldCodes.Invalid)]
    public void PersonName_NotAllowed_GivesItsCode(string? text, string code) =>
        AssertInvalid(PersonName.Parse("name", text), "name", code);

    // Not theory data: a test runner cannot carry broken UTF-16 between processes.
    [Fact]
    public void PersonName_LoneSurrogate_IsInvalid()
    {
        foreach (var text in new[] { "Synth\uD800", "\uDC00Synth", "Syn\uD800th", "\uD800\uD800\uDC00" })
        {
            AssertInvalid(PersonName.Parse("name", text), "name", FieldCodes.Invalid);
        }
    }

    [Theory]
    [InlineData("a", 99, true)]
    [InlineData("a", 100, true)]
    [InlineData("a", 101, false)]
    [InlineData("\U0001E900", 100, true)]
    [InlineData("\U0001E900", 101, false)]
    [InlineData("i\u0301", 100, true)]
    public void PersonName_Length_CountsComposedCodePoints(string letter, int count, bool accepted)
    {
        var result = PersonName.Parse("name", string.Concat(Enumerable.Repeat(letter, count)));

        if (accepted)
        {
            Assert.Null(result.Failure);
        }
        else
        {
            AssertInvalid(result, "name", FieldCodes.TooLong);
        }
    }

    [Theory]
    // 18 years: the day before, the day and the day after.
    [InlineData("2008-06-15", "2026-06-14", FieldCodes.UnderAge)]
    [InlineData("2008-06-15", "2026-06-15", null)]
    [InlineData("2008-06-15", "2026-06-16", null)]
    // Born on 29 February: 18 on 1 March of a common year, on 29 February of a leap year.
    [InlineData("2008-02-29", "2026-02-28", FieldCodes.UnderAge)]
    [InlineData("2008-02-29", "2026-03-01", null)]
    [InlineData("2008-02-28", "2026-02-28", null)]
    // 120 years: the last day at 120 and the day of turning 121.
    [InlineData("1906-06-16", "2026-06-15", null)]
    [InlineData("1905-06-16", "2026-06-15", null)]
    [InlineData("1905-06-15", "2026-06-15", FieldCodes.OverAge)]
    [InlineData("1904-02-29", "2025-02-28", null)]
    [InlineData("1904-02-29", "2025-03-01", FieldCodes.OverAge)]
    [InlineData("2027-01-01", "2026-06-15", FieldCodes.UnderAge)]
    [InlineData("9999-12-31", "2026-06-15", FieldCodes.UnderAge)]
    [InlineData("0001-01-01", "2026-06-15", FieldCodes.OverAge)]
    public void DateOfBirth_AgeOnTheDay_IsCheckedAtTheBoundary(string birth, string today, string? code)
    {
        var result = DateOfBirth.Parse("dateOfBirth", birth, DateOnly.Parse(today, CultureInfo.InvariantCulture));

        if (code is null)
        {
            Assert.Equal(DateOnly.Parse(birth, CultureInfo.InvariantCulture), result.Value);
        }
        else
        {
            AssertInvalid(result, "dateOfBirth", code);
        }
    }

    [Theory]
    [InlineData(null, FieldCodes.Required)]
    [InlineData("", FieldCodes.Required)]
    [InlineData("1990-1-2", FieldCodes.Invalid)]
    [InlineData("02/01/1990", FieldCodes.Invalid)]
    [InlineData("1990-02-30", FieldCodes.Invalid)]
    [InlineData("2001-02-29", FieldCodes.Invalid)]
    [InlineData(" 1990-01-02", FieldCodes.Invalid)]
    [InlineData("1990-01-02T00:00:00", FieldCodes.Invalid)]
    public void DateOfBirth_NotAnExactDate_GivesItsCode(string? text, string code) =>
        AssertInvalid(DateOfBirth.Parse("dateOfBirth", text, new DateOnly(2026, 6, 15)), "dateOfBirth", code);

    [Fact]
    public void Country_List_HasThe249AssignedCodesAndTheTwoInventedOnes()
    {
        Assert.Equal(249 + 2, Country.Codes.Count);
        Assert.Equal("XV", Country.Parse("nationality", "XV").Value.Code);
        Assert.Equal("XY", Country.Parse("nationality", "XY").Value.Code);
        Assert.All(Country.Codes, code => Assert.Matches("^[A-Z]{2}$", code));
        Assert.Equal("PE", Country.Parse("nationality", "PE").Value.Code);
    }

    [Theory]
    [InlineData(null, FieldCodes.Required)]
    [InlineData("pe", FieldCodes.Invalid)]
    [InlineData("PER", FieldCodes.Invalid)]
    [InlineData("ZZ", FieldCodes.Invalid)]
    [InlineData("XX", FieldCodes.Invalid)]
    [InlineData("UK", FieldCodes.Invalid)]
    [InlineData("604", FieldCodes.Invalid)]
    public void Country_NotInTheList_GivesItsCode(string? text, string code) =>
        AssertInvalid(Country.Parse("nationality", text), "nationality", code);

    [Theory]
    [InlineData("AB123", FieldCodes.TooShort)]
    [InlineData("A-B.1 2-3", FieldCodes.TooShort)]
    [InlineData("AB1234", null)]
    [InlineData("AB12345", null)]
    [InlineData("AB12345678901234567", null)]
    [InlineData("AB123456789012345678", null)]
    [InlineData("A B-1.23456789012345678", null)]
    [InlineData("AB1234567890123456789", FieldCodes.TooLong)]
    [InlineData(null, FieldCodes.Required)]
    [InlineData("", FieldCodes.Invalid)]
    [InlineData(" -. ", FieldCodes.Invalid)]
    [InlineData("AB/123456", FieldCodes.Invalid)]
    // An Arabic-Indic digit, a dotless i, a long s and a full-width digit: none is ASCII, whatever upper-casing makes of it.
    [InlineData("AB12345\u0661", FieldCodes.Invalid)]
    [InlineData("AB12345\u0131", FieldCodes.Invalid)]
    [InlineData("AB12345\u017F", FieldCodes.Invalid)]
    [InlineData("AB12345\uFF11", FieldCodes.Invalid)]
    public void DocumentNumber_AfterNormalization_IsChecked(string? text, string? code)
    {
        var result = DocumentNumber.Parse("documentNumber", text);

        if (code is null)
        {
            Assert.Null(result.Failure);
        }
        else
        {
            AssertInvalid(result, "documentNumber", code);
        }
    }

    [Fact]
    public void DocumentNumber_Formatted_IsNormalizedAndLast4ComesFromIt()
    {
        var number = DocumentNumber.Parse("documentNumber", " zz-12.34 5-a ").Value;

        Assert.Equal("ZZ12345A", number.Value);
        Assert.Equal("345A", number.Last4);
    }

    [Fact]
    public void ClosedLists_ExactNames_AreAcceptedAndNothingElse()
    {
        AssertClosed<DocumentType>("Passport", "NationalId", "ResidencePermit");
        AssertClosed<Occupation>(
            "Salaried", "PublicSector", "SelfEmployed", "BusinessOwner", "CashIntensiveTrade", "Student", "Retired", "NotEmployed");
        AssertClosed<MonthlyVolume>("Under1000", "From1000To4999", "From5000To19999", "From20000");
        AssertClosed<SourceOfFunds>(
            "Salary", "BusinessIncome", "Savings", "Investments", "Pension", "FamilySupport", "Inheritance", "PropertySale");
    }

    private static void AssertClosed<T>(params string[] names)
        where T : struct, Enum
    {
        Assert.Equal(names, Enum.GetNames<T>());
        Assert.All(names, name => Assert.Equal(name, ClosedList.Parse<T>("field", name).Value.ToString()));
        foreach (var text in new[] { "0", "1", names[0].ToUpperInvariant(), $" {names[0]}", $"{names[0]},{names[1]}" })
        {
            AssertInvalid(ClosedList.Parse<T>("field", text), "field", FieldCodes.Invalid);
        }

        AssertInvalid(ClosedList.Parse<T>("field", null), "field", FieldCodes.Required);
    }

    private static void AssertInvalid<T>(Result<T> result, string field, string code)
    {
        var failure = Assert.IsType<InvalidFields>(result.Failure);
        Assert.Equal(new FieldError(field, code), Assert.Single(failure.Errors));
    }
}
