using System.Globalization;
using System.Text;

namespace VeriTier.Domain.Screening;

/// <summary>A full name in the form in which names are compared (ADR-0012). Other alphabets are not transliterated.</summary>
public sealed class NormalizedName
{
    // Letters that Unicode does not decompose.
    private static readonly Dictionary<int, string> _letters = new()
    {
        ['ß'] = "ss",
        ['æ'] = "ae",
        ['œ'] = "oe",
        ['ø'] = "o",
        ['đ'] = "d",
        ['ð'] = "d",
        ['ł'] = "l",
        ['þ'] = "th",
        ['ı'] = "i",
    };

    private static readonly HashSet<string> _honorifics =
        ["mr", "mrs", "ms", "miss", "dr", "prof", "sir", "sr", "sra", "srta", "don", "dona", "ing", "lic"];

    private NormalizedName(string[] tokens)
    {
        Tokens = tokens;
        SortedText = string.Join(' ', tokens);
        Letters = tokens.Sum(token => token.Length);
    }

    /// <summary>In ordinal order, so the order in which a name was written has no effect.</summary>
    public IReadOnlyList<string> Tokens { get; }

    public string SortedText { get; }

    public int Letters { get; }

    public static NormalizedName From(string fullName)
    {
        ArgumentNullException.ThrowIfNull(fullName);
        var text = new StringBuilder(fullName.Length);
        // The compatibility form also turns full-width and other styled letters into plain ones.
        foreach (var rune in fullName.Normalize(NormalizationForm.FormKD).EnumerateRunes())
        {
            // The apostrophes that keyboards, phones and Unicode's letter version write, and two letters nobody can see.
            if (IsMark(rune) || rune.Value is '\'' or '\u2018' or '\u2019' or '\u02BC' or '\u115F' or '\u1160')
            {
                continue;
            }

            var lower = Rune.ToLowerInvariant(rune);
            if (!Rune.IsLetter(lower))
            {
                text.Append(' ');
            }
            else if (_letters.TryGetValue(lower.Value, out var replacement))
            {
                text.Append(replacement);
            }
            else
            {
                text.Append(lower.ToString());
            }
        }

        var tokens = text.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var start = 0;
        while (tokens.Length - start > 2 && _honorifics.Contains(tokens[start]))
        {
            start++;
        }

        tokens = tokens[start..];
        Array.Sort(tokens, StringComparer.Ordinal);
        return new NormalizedName(tokens);
    }

    private static bool IsMark(Rune rune) => Rune.GetUnicodeCategory(rune)
        is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;
}
