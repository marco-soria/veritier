namespace VeriTier.Api.IntegrationTests;

/// <summary>Not a check: <c>scripts/demo.ps1</c> runs it alone, and it writes <see cref="DemoStory"/> to the database of the demo.</summary>
public sealed class DemoFiles
{
    [Fact(Explicit = true)]
    public async Task Write()
    {
        var database = Environment.GetEnvironmentVariable(PastFiles.Variable);
        Assert.False(string.IsNullOrEmpty(database), $"{PastFiles.Variable} is not set.");
        await using var story = new DemoStory(database);
        await story.WriteAsync();
    }
}
