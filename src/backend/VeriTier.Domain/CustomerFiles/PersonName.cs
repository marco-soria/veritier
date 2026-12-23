using System.Globalization;
using System.Text;

namespace VeriTier.Domain.CustomerFiles;

/// <summary>A given or family name, trimmed and in Unicode NFC.</summary>
public sealed class PersonName
{
    /// <summary>In Unicode code points, as PostgreSQL counts them.</summary>
    public const int MaxLength = 100;

    private PersonName(string value) => Value = value;

    public string Value { get; }

    public static Result<PersonName> Parse(string field, string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return new InvalidFields(field, FieldCodes.Required);
        }

        // A surrogate without its pair is not text, and Normalize throws on it.
        if (!IsWellFormed(text))
        {
            return new InvalidFields(field, FieldCodes.Invalid);
        }

        var name = text.Trim().Normalize(NormalizationForm.FormC);
        if (!name.EnumerateRunes().All(IsAllowed) || !name.EnumerateRunes().Any(Rune.IsLetter))
        {
            return new InvalidFields(field, FieldCodes.Invalid);
        }

        return name.EnumerateRunes().Count() > MaxLength
            ? new InvalidFields(field, FieldCodes.TooLong)
            : new PersonName(name);
    }

    /// <summary>For values that were validated when they were saved.</summary>
    public static PersonName FromStored(string value) => new(value);

    private static bool IsWellFormed(string text)
    {
        for (var index = 0; index < text.Length; index++)
        {
            if (char.IsSurrogate(text[index]))
            {
                if (!Rune.TryGetRuneAt(text, index, out _))
                {
                    return false;
                }

                index++;
            }
        }

        return true;
    }

    // U+2019 is the apostrophe that phones and word processors type.
    private static bool IsAllowed(Rune rune) =>
        Rune.IsLetter(rune)
        || Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark
            or UnicodeCategory.SpacingCombiningMark
            or UnicodeCategory.EnclosingMark
        || rune.Value is ' ' or '\'' or '\u2019' or '-' or '.';
}
