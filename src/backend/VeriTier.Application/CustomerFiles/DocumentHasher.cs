using System.Security.Cryptography;
using System.Text;
using VeriTier.Domain;
using VeriTier.Domain.CustomerFiles;

namespace VeriTier.Application.CustomerFiles;

/// <summary>Turns a document into the fingerprint that finds duplicates (ADR-0009). Not a port: HMAC does no I/O.</summary>
public sealed class DocumentHasher
{
    public const int MinKeyBytes = 32;

    private const string Format = "veritier-document-v1";

    private readonly byte[] _key;

    public DocumentHasher(byte[] key)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentOutOfRangeException.ThrowIfLessThan(key.Length, MinKeyBytes);
        _key = key;
    }

    public IdentityDocument Identify(DocumentType type, Country issuingCountry, DocumentNumber number)
    {
        ArgumentNullException.ThrowIfNull(issuingCountry);
        ArgumentNullException.ThrowIfNull(number);
        var text = CanonicalForm.Write(Format, type.ToString(), issuingCountry.Code, number.Value);
        return new IdentityDocument(
            type, issuingCountry, HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(text)), number.Last4);
    }
}
