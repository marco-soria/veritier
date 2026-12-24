using System.Globalization;
using System.Text;
using VeriTier.Domain;
using VeriTier.Domain.CustomerFiles;

namespace VeriTier.Application;

// What the lists of files, cases and decisions share (ADR-0019).

/// <summary>By the time of what the list shows.</summary>
public enum ListOrder
{
    NewestFirst,
    OldestFirst,
}

/// <summary>What somebody typed to find a name. A class, so that <c>ToString()</c> never prints it.</summary>
public sealed class SearchText
{
    /// <summary>The name of the field in a request body.</summary>
    public const string Field = "text";

    /// <summary>Letters and digits. Signs do not count, because names are compared without them.</summary>
    public const int MinLength = 2;

    /// <summary>In Unicode code points, with the signs.</summary>
    public const int MaxLength = 100;

    private SearchText(string value) => Value = value;

    public string Value { get; }

    public static Result<SearchText> Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var trimmed = text.Trim();
        var runes = trimmed.EnumerateRunes().ToArray();
        // PostgreSQL refuses a zero character. Half of a surrogate pair is read as the replacement character.
        if (runes.Any(rune => Rune.IsControl(rune) || rune == Rune.ReplacementChar))
        {
            return new InvalidFields(Field, FieldCodes.Invalid);
        }

        if (runes.Length > MaxLength)
        {
            return new InvalidFields(Field, FieldCodes.TooLong);
        }

        var letters = runes.Count(Rune.IsLetterOrDigit);
        return letters >= MinLength
            ? new SearchText(trimmed)
            : new InvalidFields(Field, letters == 0 && runes.Length > 0 ? FieldCodes.Invalid : FieldCodes.TooShort);
    }
}

/// <summary>
/// A place in an order: a time and, among equal times, the id of a file. A position, so any time and id give an answer, also when that
/// file has moved.
/// </summary>
public sealed record TimeCursor(DateTimeOffset Time, Guid Id)
{
    // As precise as PostgreSQL.
    private const string TimeFormat = "yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'";
    private const int TimeLength = 27;

    public static TimeCursor? Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        // The length, because Guid ignores white space at both ends.
        return text.Length == TimeLength + 1 + 36 && text[TimeLength] == '_'
            && DateTimeOffset.TryParseExact(
                text[..TimeLength], TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time)
            && Guid.TryParseExact(text[(TimeLength + 1)..], "D", out var id)
                ? new TimeCursor(time, id)
                : null;
    }

    public override string ToString() => $"{Time.UtcDateTime.ToString(TimeFormat, CultureInfo.InvariantCulture)}_{Id:D}";
}

/// <summary>One page of a list.</summary>
/// <param name="items">In the order that was asked for.</param>
/// <param name="next">Pass it as <c>after</c> for the next page, with the same criteria and order; null on the last one.</param>
/// <param name="total">How many match, on the first page only. It can change while somebody reads.</param>
public sealed class ListPage<T>(IReadOnlyList<T> items, string? next, int? total)
{
    public const int Size = 50;

    public IReadOnlyList<T> Items { get; } = items;

    public string? Next { get; } = next;

    public int? Total { get; } = total;

    internal static async Task<ListPage<T>> ReadAsync(
        Func<int, Task<IReadOnlyList<T>>> list, Func<Task<int>> count, bool isFirst, Func<T, string> cursorOf)
    {
        // One more than a page tells whether there is another.
        var items = await list(Size + 1);
        var hasMore = items.Count > Size;
        int? total = !isFirst ? null : hasMore ? await count() : items.Count;
        return hasMore
            ? new ListPage<T>([.. items.Take(Size)], cursorOf(items[Size - 1]), total)
            : new ListPage<T>(items, null, total);
    }
}

/// <summary>Reads the criteria of a list and collects what is wrong with them.</summary>
internal sealed class CriteriaReader
{
    public List<FieldError> Errors { get; } = [];

    public SearchText? Text(string? text)
    {
        if (text is null)
        {
            return null;
        }

        var parsed = SearchText.Parse(text);
        return Keep(parsed.Failure) ? parsed.Value : null;
    }

    /// <summary>An exact name of its closed list. Null when it is not there.</summary>
    public T? Choice<T>(string field, string? text)
        where T : struct, Enum
    {
        if (text is null)
        {
            return null;
        }

        var parsed = ClosedList.Parse<T>(field, text);
        return Keep(parsed.Failure) ? parsed.Value : null;
    }

    private bool Keep(Failure? failure)
    {
        if (failure is InvalidFields invalid)
        {
            Errors.AddRange(invalid.Errors);
        }

        return failure is null;
    }
}
