namespace VeriTier.Domain.CustomerFiles;

/// <summary>A normalized document number. It lives only during the request: a file keeps the fingerprint and the last 4.</summary>
public sealed class DocumentNumber
{
    public const int MinLength = 6;
    public const int MaxLength = 20;

    private DocumentNumber(string value) => Value = value;

    public string Value { get; }

    public string Last4 => Value[^4..];

    public static Result<DocumentNumber> Parse(string field, string? text)
    {
        if (text is null)
        {
            return new InvalidFields(field, FieldCodes.Required);
        }

        var number = string.Concat(text.Where(character => character is not (' ' or '-' or '.')));
        // Before the upper-casing, which turns some other letters into ASCII ones.
        if (number.Length == 0 || !number.All(char.IsAsciiLetterOrDigit))
        {
            return new InvalidFields(field, FieldCodes.Invalid);
        }

        return number.Length switch
        {
            < MinLength => new InvalidFields(field, FieldCodes.TooShort),
            > MaxLength => new InvalidFields(field, FieldCodes.TooLong),
            _ => new DocumentNumber(number.ToUpperInvariant()),
        };
    }
}
