using System.Globalization;
using System.Text;

namespace VeriTier.Domain;

/// <summary>
/// The text that audit entries, evidence and document fingerprints are hashed from (ADR-0009, ADR-0010, ADR-0014): a line with the format
/// and its version, then one line per field. A value is written as its length in UTF-8 bytes, a colon and the value; no
/// value is <c>-</c>. The lengths make the text unambiguous whatever the values contain.
/// </summary>
public static class CanonicalForm
{
    public static string Write(string format, params ReadOnlySpan<string?> fields)
    {
        var text = new StringBuilder(format).Append('\n');
        foreach (var field in fields)
        {
            if (field is null)
            {
                text.Append('-');
            }
            else
            {
                text.Append(CultureInfo.InvariantCulture, $"{Encoding.UTF8.GetByteCount(field)}:{field}");
            }

            text.Append('\n');
        }

        return text.ToString();
    }

    /// <summary>In UTC with microseconds, as <see cref="StoredTime"/> cuts it.</summary>
    public static string Time(DateTimeOffset time) =>
        time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture);
}
