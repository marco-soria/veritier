using System.Text.Json;
using VeriTier.Application.Screening;

namespace VeriTier.Adapters.ScreeningLists;

/// <summary>The synthetic list, built into the assembly. Every name in it is invented.</summary>
public sealed class EmbeddedScreeningListSource : IScreeningListSource
{
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    public async Task<SourceEdition> GetEditionAsync(CancellationToken cancellationToken)
    {
        await using var file = Open();
        return (await JsonSerializer.DeserializeAsync<SourceEdition>(file, _json, cancellationToken))!;
    }

    /// <summary>The file as it was released, for the test that pins its hash.</summary>
    public static Stream Open() => typeof(EmbeddedScreeningListSource).Assembly.GetManifestResourceStream("edition.json")!;
}
