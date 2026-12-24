using Microsoft.EntityFrameworkCore;
using VeriTier.Application;

namespace VeriTier.Adapters.Persistence;

/// <summary>
/// Finds files by the starts of the words of their name (ADR-0019). PostgreSQL normalizes the name and the text with the same
/// expression, so what it cannot normalize perfectly is still the same on both sides.
/// </summary>
internal static class NameSearch
{
    /// <summary>Built in since PostgreSQL 17. It does not depend on the libraries of the server's operating system.</summary>
    internal const string Collation = "pg_c_utf8";

    // Marks of the alphabets that write them, the apostrophes, and two letters that nobody can see, as in NormalizedName.
    private const string Dropped =
        @"[\u0300-\u036f\u0483-\u0489\u0591-\u05bd\u064b-\u065f\u0670\u1ab0-\u1aff\u1dc0-\u1dff\u20d0-\u20ff\u3099\u309a\ufe20-\ufe2f"
        + @"''\u2018\u2019\u02bc\u115f\u1160]";

    // Only letters, digits and single spaces are left, so LIKE has nothing to escape. A text without a word finds nothing.
    private static readonly string _matching = $$"""
        SELECT id AS "Value" FROM customer_files
        WHERE ' ' || {{Normalized("given_name || ' ' || family_name")}} LIKE ALL (ARRAY(
            SELECT '% ' || word || '%' FROM regexp_split_to_table({{Normalized("{0}::text")}}, ' ') AS word WHERE word <> ''))
            AND {{Normalized("{0}::text")}} <> ''
        """;

    /// <summary>
    /// The ids of the files that match. Not a list: it becomes a subquery of the statement that uses it, with the text as a
    /// parameter.
    /// </summary>
    public static IQueryable<Guid> IdsOfMatching(this VeriTierDbContext database, SearchText text) =>
        database.Database.SqlQueryRaw<Guid>(_matching, text.Value);

    internal static string Normalized(string operand) => $"""
        btrim(regexp_replace(replace(replace(replace(replace(translate(lower(regexp_replace(
        normalize({operand}, NFKD) COLLATE "{Collation}", '{Dropped}', '', 'g')),
        'øđðłıς', 'oddliσ'), 'ß', 'ss'), 'æ', 'ae'), 'œ', 'oe'), 'þ', 'th'), '[^[:alnum:]]+', ' ', 'g'))
        """;
}
