using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace VeriTier.Domain.Screening;

/// <summary>Ties a comparison to the audit trail (ADR-0021), as <c>AssessmentEvidence</c> does for a submission. It covers every column and every hit.</summary>
public static class ComparisonEvidence
{
    /// <summary>The first line of the canonical form. A new field needs a new version.</summary>
    private const string Format = "veritier-comparison-evidence-v1";

    public static string ToCanonicalForm(FileComparison comparison)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        List<string> fields =
        [
            comparison.Id.ToString("D"),
            comparison.CustomerFileId.ToString("D"),
            comparison.RiskAssessmentId.ToString("D"),
            comparison.ScreeningListId.ToString("D"),
            Text(comparison.ListNumber),
            Text(comparison.RuleVersion),
            Text(comparison.Threshold),
            Text(comparison.NewHits),
            comparison.ComparedBy.ToString("D"),
            CanonicalForm.Time(comparison.ComparedAt),
            Text(comparison.Hits.Count),
        ];
        // In an order of its own: the database returns the rows in any.
        foreach (var hit in comparison.Hits.OrderBy(hit => hit.Reference, StringComparer.Ordinal))
        {
            fields.AddRange(
            [
                hit.Reference,
                Text(hit.NameIndex),
                Text(hit.SortedText),
                Text(hit.TokenAlignment),
                hit.SameDateOfBirth ? "true" : "false",
                hit.SameNationality ? "true" : "false",
                hit.Novelty.ToString(),
            ]);
        }

        return CanonicalForm.Write(Format, [.. fields]);
    }

    public static byte[] ComputeHash(FileComparison comparison) => SHA256.HashData(Encoding.UTF8.GetBytes(ToCanonicalForm(comparison)));

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);

    // Four decimals, as they are rounded and stored.
    private static string Text(decimal score) => score.ToString("0.0000", CultureInfo.InvariantCulture);
}
