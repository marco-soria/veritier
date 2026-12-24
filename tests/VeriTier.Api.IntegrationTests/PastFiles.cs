namespace VeriTier.Api.IntegrationTests;

/// <summary>
/// Not a check: it writes files from two months ago for the end-to-end tests of "Retention", because their api has the real clock.
/// <c>scripts/e2e.ps1</c> runs it alone, against its own database.
/// </summary>
public sealed class PastFiles
{
    public const string Variable = "VERITIER_E2E_DATABASE";

    [Fact(Explicit = true)]
    public async Task Write()
    {
        var database = Environment.GetEnvironmentVariable(Variable);
        Assert.False(string.IsNullOrEmpty(database), $"{Variable} is not set.");
        await using var world = new RetentionWorld(database);
        await world.PublishAsync("first");
        await RetentionWorld.CloseAsync(world.Analyst, await world.ApprovedWithHitAsync(), 3);
        await world.InStateAsync("Rejected");
        await world.InStateAsync("Approved");
        // More than one request, so that the run can be seen.
        for (var index = 0; index < 30; index++)
        {
            await world.CreateAsync();
        }

        // Somebody changed this one in the database, so it is refused.
        var changed = await world.CreateAsync("Quiladran", "Wexustra");
        await Database.ExecuteAsync(database, $"UPDATE customer_files SET updated_at = updated_at - interval '1 hour' WHERE id = '{changed}'");
        Assert.NotEmpty((await AuditCheck.ReportAsync(world.Factory.Services)).Failures);
    }
}
