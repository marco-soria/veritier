using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using VeriTier.Domain.Screening;

namespace VeriTier.Domain.RiskScoring;

/// <summary>
/// Ties a screening run and its assessment to the audit trail (ADR-0014). The entry of the submission stores this hash, so
/// a score, a hit or a point that changes in the database no longer matches it. The ids of the file, the run and the
/// assessment are part of it, so evidence cannot be moved to another file. It has codes, numbers and references, never a
/// name, a date of birth, a country or a document.
/// </summary>
public static class AssessmentEvidence
{
    /// <summary>The first line of the canonical form. A new field needs a new version.</summary>
    private const string Format = "veritier-evidence-v1";

    public static string ToCanonicalForm(ScreeningRun run, RiskAssessment assessment)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(assessment);
        // Both sides of every link, so that one that is broken in the database shows too. Each list starts with its length.
        List<string> fields =
        [
            Text(run.Id),
            Text(run.CustomerFileId),
            Text(run.ScreeningListId),
            Text(run.ListNumber),
            Text(run.RuleVersion),
            Text(run.Threshold),
            CanonicalForm.Time(run.RanAt),
            Text(run.Hits.Count),
        ];
        // In an order of its own: the database returns the rows in any.
        foreach (var hit in run.Hits.OrderBy(hit => hit.Reference, StringComparer.Ordinal))
        {
            fields.AddRange(
            [
                hit.Reference,
                Text(hit.NameIndex),
                Text(hit.SortedText),
                Text(hit.TokenAlignment),
                Text(hit.SameDateOfBirth),
                Text(hit.SameNationality),
            ]);
        }

        fields.AddRange(
        [
            Text(assessment.Id),
            Text(assessment.CustomerFileId),
            Text(assessment.ScreeningRunId),
            Text(assessment.PolicyVersion),
            Text(assessment.Points),
            assessment.Tier.ToString(),
            CanonicalForm.Time(assessment.AssessedAt),
            string.Join(',', assessment.Rules),
            Text(assessment.Contributions.Count),
        ]);
        foreach (var contribution in assessment.Contributions.OrderBy(contribution => contribution.Position))
        {
            fields.AddRange(
            [
                Text(contribution.Position),
                contribution.Factor.ToString(),
                contribution.Value,
                string.Join(',', contribution.Causes),
                Text(contribution.Points),
            ]);
        }

        return CanonicalForm.Write(Format, [.. fields]);
    }

    public static byte[] ComputeHash(ScreeningRun run, RiskAssessment assessment) =>
        SHA256.HashData(Encoding.UTF8.GetBytes(ToCanonicalForm(run, assessment)));

    private static string Text(Guid id) => id.ToString("D");

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);

    // Four decimals, as they are rounded and stored.
    private static string Text(decimal score) => score.ToString("0.0000", CultureInfo.InvariantCulture);

    private static string Text(bool value) => value ? "true" : "false";
}
