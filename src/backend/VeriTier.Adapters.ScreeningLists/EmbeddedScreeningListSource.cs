using System.Text.Json;
using VeriTier.Application.Screening;

namespace VeriTier.Adapters.ScreeningLists;

/// <summary>The editions of the synthetic list, built into the assembly. Every name in it is invented.</summary>
public sealed class EmbeddedScreeningListSource : IScreeningListSource
{
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    /// <summary>Oldest first.</summary>
    public static IReadOnlyList<string> Names { get; } = ["2026-12", "2026-12-24"];

    public async Task<IReadOnlyList<SourceEdition>> GetEditionsAsync(CancellationToken cancellationToken)
    {
        var editions = new List<SourceEdition>();
        foreach (var name in Names)
        {
            await using var file = Open(name);
            editions.Add((await JsonSerializer.DeserializeAsync<SourceEdition>(file, _json, cancellationToken))!);
        }

        return editions;
    }

    /// <summary>The file as it was released, for the test that pins its hash.</summary>
    public static Stream Open(string name) =>
        typeof(EmbeddedScreeningListSource).Assembly.GetManifestResourceStream($"{name}.json")!;
}
