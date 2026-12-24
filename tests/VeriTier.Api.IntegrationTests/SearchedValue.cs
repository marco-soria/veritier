namespace VeriTier.Api.IntegrationTests;

/// <summary>Tests that look for a value where it must not be. Ids, hashes and times are there too, and four digits are in a hash by chance.</summary>
internal static class SearchedValue
{
    /// <summary>
    /// Fails when chance alone can put a value in a hexadecimal text, a uuid or a time: it is short, and every letter is one of A to F, or
    /// T or Z as in a time.
    /// </summary>
    public static void AssertNotByChance(IEnumerable<string> values) => Assert.All(values, value => Assert.True(
        value.Length >= 8 || value.Any(letter => char.IsAsciiLetter(letter) && !"ABCDEFTZ".Contains(char.ToUpperInvariant(letter), StringComparison.Ordinal)),
        $"\"{value}\" can be in a hash, a uuid or a time by chance."));
}
