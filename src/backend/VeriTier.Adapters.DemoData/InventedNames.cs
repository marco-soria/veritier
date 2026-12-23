namespace VeriTier.Adapters.DemoData;

/// <summary>Names made of syllables of their own, which the screening list does not use, never of real first names and surnames.</summary>
public sealed class InventedNames(Random random)
{
    private static readonly string[] _starts =
        ["blor", "chiv", "dwas", "flon", "gwib", "hurn", "jask", "krel", "lomp", "nurv", "pliv", "quab", "rusk", "snib", "thrun", "vlam", "wurt", "zib"];

    private static readonly string[] _middles = ["a", "e", "i", "o", "u", "ae", "io"];

    private static readonly string[] _ends =
        ["bax", "cund", "dril", "fenk", "gost", "hask", "jorn", "kell", "lomb", "nisk", "parn", "rell", "sket", "tand", "vip", "wick"];

    public string Next()
    {
        var word = random.Pick(_starts) + random.Pick(_middles) + random.Pick(_ends);
        return char.ToUpperInvariant(word[0]) + word[1..];
    }

    /// <summary>One or two words.</summary>
    public string NextFamily() => random.Next(100) < 35 ? $"{Next()} {Next()}" : Next();
}

internal static class RandomExtensions
{
    public static T Pick<T>(this Random random, IReadOnlyList<T> items) => items[random.Next(items.Count)];
}
