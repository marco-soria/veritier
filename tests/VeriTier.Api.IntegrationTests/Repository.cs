namespace VeriTier.Api.IntegrationTests;

internal static class Repository
{
    public static string PathOf(params string[] parts)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "VeriTier.slnx")))
        {
            directory = directory.Parent ?? throw new InvalidOperationException("VeriTier.slnx was not found.");
        }

        return Path.Combine([directory.FullName, .. parts]);
    }
}
