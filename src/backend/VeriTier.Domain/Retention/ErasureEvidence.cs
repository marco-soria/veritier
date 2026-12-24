using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace VeriTier.Domain.Retention;

/// <summary>Ties the record of an erasure to the audit trail (ADR-0022). It covers every column.</summary>
public static class ErasureEvidence
{
    /// <summary>The first line of the canonical form. A new field needs a new version.</summary>
    private const string Format = "veritier-erasure-evidence-v1";

    public static string ToCanonicalForm(FileErasure erasure)
    {
        ArgumentNullException.ThrowIfNull(erasure);
        return CanonicalForm.Write(
            Format,
            [
                erasure.CustomerFileId.ToString("D"),
                erasure.Basis.ToString(),
                erasure.StartedOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                Number(erasure.PolicyVersion),
                erasure.ErasedBy.ToString("D"),
                CanonicalForm.Time(erasure.ErasedAt),
                Number(erasure.Assessments),
                Number(erasure.Decisions),
                Number(erasure.Reviews),
                Number(erasure.Comparisons),
                Number(erasure.CaseIds.Count),
                .. erasure.CaseIds.Select(id => id.ToString("D")),
            ]);

        static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
    }

    public static byte[] ComputeHash(FileErasure erasure) => SHA256.HashData(Encoding.UTF8.GetBytes(ToCanonicalForm(erasure)));
}
