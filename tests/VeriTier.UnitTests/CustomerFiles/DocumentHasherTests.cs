using VeriTier.Application.CustomerFiles;
using VeriTier.Domain.CustomerFiles;

namespace VeriTier.UnitTests.CustomerFiles;

public sealed class DocumentHasherTests
{
    private static readonly byte[] _key = [.. Enumerable.Range(0, 32).Select(value => (byte)value)];

    // Computed outside .NET. If it changes, stored fingerprints no longer match and duplicates go unseen.
    private const string Golden = "0cb5481668acaec8495f6d7cd0cf94f771ab54b7cf6b0ae34f629aae356db4be";

    [Theory]
    [InlineData("ZZ123456")]
    [InlineData("zz 123-456")]
    [InlineData(" Z.Z.1.2.3.4.5.6 ")]
    public void Identify_SameDocumentInAnyFormat_GivesTheGoldenValue(string number)
    {
        var document = Identify(_key, DocumentType.Passport, "PE", number);

        Assert.Equal(Golden, Convert.ToHexStringLower(document.Fingerprint));
        Assert.Equal("3456", document.Last4);
    }

    [Fact]
    public void Identify_AnotherTypeCountryNumberOrKey_GivesAnother()
    {
        byte[] otherKey = [.. _key.Reverse()];
        var fingerprints = new[]
        {
            Identify(_key, DocumentType.Passport, "PE", "ZZ123456"),
            Identify(_key, DocumentType.NationalId, "PE", "ZZ123456"),
            Identify(_key, DocumentType.Passport, "CL", "ZZ123456"),
            Identify(_key, DocumentType.Passport, "PE", "ZZ123457"),
            Identify(otherKey, DocumentType.Passport, "PE", "ZZ123456"),
        }.Select(document => Convert.ToHexString(document.Fingerprint));

        Assert.Equal(5, fingerprints.Distinct().Count());
    }

    [Fact]
    public void Constructor_ShortKey_Throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new DocumentHasher(new byte[31]));

    private static IdentityDocument Identify(byte[] key, DocumentType type, string country, string number) =>
        new DocumentHasher(key).Identify(
            type, Country.Parse("c", country).Value, DocumentNumber.Parse("n", number).Value);
}
