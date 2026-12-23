using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace VeriTier.Domain.Cases;

/// <summary>
/// Ties a finished case to the audit trail (ADR-0016), as <c>AssessmentEvidence</c> does for an assessment. It covers what
/// never changes after the end of the work, so it leaves out the status and the version.
/// </summary>
public static class ReviewCaseEvidence
{
    /// <summary>The first line of the canonical form. A new field needs a new version.</summary>
    private const string Format = "veritier-case-evidence-v1";

    /// <remarks>Total: a check must also compute it for a case that was changed in the database.</remarks>
    public static string ToCanonicalForm(ReviewCase reviewCase)
    {
        ArgumentNullException.ThrowIfNull(reviewCase);
        List<string?> fields =
        [
            reviewCase.Id.ToString("D"),
            reviewCase.CustomerFileId.ToString("D"),
            reviewCase.RiskAssessmentId.ToString("D"),
            // The stored one: the rule that gave it can change later.
            reviewCase.Outcome?.ToString(),
            reviewCase.StartedBy?.ToString("D"),
            Time(reviewCase.StartedAt),
            reviewCase.FinishedBy?.ToString("D"),
            Time(reviewCase.FinishedAt),
            reviewCase.Findings.Count.ToString(CultureInfo.InvariantCulture),
        ];
        // In an order of its own: the database returns the rows in any.
        foreach (var finding in reviewCase.Findings.OrderBy(finding => finding.Reference, StringComparer.Ordinal))
        {
            fields.AddRange([finding.Reference, finding.Finding.ToString(), finding.Reason?.ToString()]);
        }

        return CanonicalForm.Write(Format, [.. fields]);
    }

    public static byte[] ComputeHash(ReviewCase reviewCase) =>
        SHA256.HashData(Encoding.UTF8.GetBytes(ToCanonicalForm(reviewCase)));

    private static string? Time(DateTimeOffset? time) => time is { } value ? CanonicalForm.Time(value) : null;
}
