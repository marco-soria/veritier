using VeriTier.Api;

namespace VeriTier.UnitTests;

public sealed class SeedCommandTests
{
    [Theory]
    [InlineData("", "Serve")]
    [InlineData("--environment=Production --contentRoot=/app", "Serve")]
    [InlineData("--key=", "Serve")]
    [InlineData("seed", "Seed")]
    [InlineData("seed --dry-run", "SeedDryRun")]
    [InlineData("--dry-run", "Usage")]
    [InlineData("--dry-run seed", "Usage")]
    [InlineData("seed --dryrun", "Usage")]
    [InlineData("seed --dry-run --dry-run", "Usage")]
    [InlineData("seed --environment=Production", "Usage")]
    [InlineData("Seed", "Usage")]
    [InlineData("--=value", "Usage")]
    [InlineData("synthetic", "Usage")]
    public void Parse_Arguments_ServeSeedOrShowTheUsage(string arguments, string expected) =>
        Assert.Equal(expected, SeedCommand.Parse(arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToString());
}
