using System.Buffers.Binary;
using System.Security.Cryptography;

namespace VeriTier.Domain.Audit;

/// <summary>A SHA-256 as a value: the check keeps several for each row, and an array for each would cost twice the memory.</summary>
public readonly record struct Digest(ulong First, ulong Second, ulong Third, ulong Fourth)
{
    /// <summary>Bytes of another length, which only somebody else can have written, give a digest that equals no real one.</summary>
    public static Digest From(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != SHA256.HashSizeInBytes)
        {
            bytes = SHA256.HashData(bytes);
        }

        return new Digest(
            BinaryPrimitives.ReadUInt64BigEndian(bytes),
            BinaryPrimitives.ReadUInt64BigEndian(bytes[8..]),
            BinaryPrimitives.ReadUInt64BigEndian(bytes[16..]),
            BinaryPrimitives.ReadUInt64BigEndian(bytes[24..]));
    }

    /// <summary>In lowercase hexadecimal.</summary>
    public override string ToString() => $"{First:x16}{Second:x16}{Third:x16}{Fourth:x16}";
}
