using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace VeriTier.Domain.Reviews;

/// <summary>Ties a review to the audit trail (ADR-0020), as <c>DecisionEvidence</c> does for a decision. It covers every column.</summary>
public static class ReviewEvidence
{
    /// <summary>The first line of the canonical form. A new field needs a new version.</summary>
    private const string Format = "veritier-review-evidence-v1";

    public static string ToCanonicalForm(FileReview review)
    {
        ArgumentNullException.ThrowIfNull(review);
        return CanonicalForm.Write(
            Format,
            review.Id.ToString("D"),
            review.CustomerFileId.ToString("D"),
            review.RiskAssessmentId.ToString("D"),
            review.Reason.ToString(),
            review.DueOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            review.StartedBy.ToString("D"),
            CanonicalForm.Time(review.StartedAt));
    }

    public static byte[] ComputeHash(FileReview review) => SHA256.HashData(Encoding.UTF8.GetBytes(ToCanonicalForm(review)));
}
