using System.Security.Cryptography;
using System.Text;

namespace VeriTier.Domain.Retention;

/// <summary>Ties a closing to the audit trail (ADR-0022), as <c>ReviewEvidence</c> does for a review. It covers every column.</summary>
public static class ClosureEvidence
{
    /// <summary>The first line of the canonical form. A new field needs a new version.</summary>
    private const string Format = "veritier-closure-evidence-v1";

    public static string ToCanonicalForm(FileClosure closure)
    {
        ArgumentNullException.ThrowIfNull(closure);
        return CanonicalForm.Write(
            Format,
            closure.Id.ToString("D"),
            closure.CustomerFileId.ToString("D"),
            closure.Reason.ToString(),
            closure.ClosedBy.ToString("D"),
            CanonicalForm.Time(closure.ClosedAt));
    }

    public static byte[] ComputeHash(FileClosure closure) => SHA256.HashData(Encoding.UTF8.GetBytes(ToCanonicalForm(closure)));
}
