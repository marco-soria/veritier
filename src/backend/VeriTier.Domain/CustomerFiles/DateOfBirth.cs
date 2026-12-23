using System.Globalization;

namespace VeriTier.Domain.CustomerFiles;

public static class DateOfBirth
{
    public const int MinimumAge = 18;
    public const int MaximumAge = 120;

    public static Result<DateOnly> Parse(string field, string? text, DateOnly today)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return new InvalidFields(field, FieldCodes.Required);
        }

        if (!DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return new InvalidFields(field, FieldCodes.Invalid);
        }

        return AgeOn(date, today) switch
        {
            < MinimumAge => new InvalidFields(field, FieldCodes.UnderAge),
            > MaximumAge => new InvalidFields(field, FieldCodes.OverAge),
            _ => date,
        };
    }

    // Not AddYears: it moves 29 February to 28 February, a day before the birthday.
    private static int AgeOn(DateOnly birth, DateOnly today) =>
        today.Year - birth.Year - ((today.Month, today.Day).CompareTo((birth.Month, birth.Day)) < 0 ? 1 : 0);
}
