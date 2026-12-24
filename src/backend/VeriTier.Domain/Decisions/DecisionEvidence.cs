using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace VeriTier.Domain.Decisions;

/// <summary>Ties a decision to the audit trail (ADR-0017), as <c>AssessmentEvidence</c> does for an assessment. It covers every column.</summary>
public static class DecisionEvidence
{
    /// <summary>The first line of the canonical form. A new field needs a new version.</summary>
    private const string Format = "veritier-decision-evidence-v1";

    public static string ToCanonicalForm(CustomerFileDecision decision)
    {
        ArgumentNullException.ThrowIfNull(decision);
        return CanonicalForm.Write(
            Format,
            decision.Id.ToString("D"),
            decision.CustomerFileId.ToString("D"),
            decision.RiskAssessmentId.ToString("D"),
            decision.Kind.ToString(),
            decision.Reason?.ToString(),
            decision.Statement ? "true" : "false",
            decision.DecidedBy.ToString("D"),
            CanonicalForm.Time(decision.DecidedAt),
            decision.NextReviewOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    }

    public static byte[] ComputeHash(CustomerFileDecision decision) =>
        SHA256.HashData(Encoding.UTF8.GetBytes(ToCanonicalForm(decision)));
}
