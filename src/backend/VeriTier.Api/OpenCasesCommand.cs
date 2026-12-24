using VeriTier.Application.Cases;
using VeriTier.Application.CustomerFiles;
using VeriTier.Domain.CustomerFiles;

namespace VeriTier.Api;

/// <summary>
/// The command <c>open-cases</c>: opens the cases of files that were submitted by a release without them (ADR-0016). Each
/// one has its own commit, so a run that stopped half way is completed by the next. The output has counts and file ids only.
/// </summary>
internal static class OpenCasesCommand
{
    public static Task<int> RunAsync(IServiceProvider services, bool dryRun, TextWriter output) =>
        SeedCommand.EndAsync(output, () => OpenAsync(services, dryRun, output));

    private static async Task<bool> OpenAsync(IServiceProvider services, bool dryRun, TextWriter output)
    {
        if (dryRun)
        {
            await output.WriteLineAsync("Dry run: nothing is written.");
        }

        var results = new List<MissingCase>();
        var isComplete = true;
        foreach (var id in await ListSubmittedAsync(services))
        {
            await using var scope = services.CreateAsyncScope();
            var result = await scope.ServiceProvider.GetRequiredService<OpenMissingCase>()
                .ExecuteAsync(id, dryRun, CancellationToken.None);
            if (result.Failure is not null)
            {
                await output.WriteLineAsync($"Refused: file {id} ({result.Failure.GetType().Name})");
                isComplete = false;
                continue;
            }

            results.Add(result.Value);
            if (result.Value == MissingCase.Opened)
            {
                await output.WriteLineAsync($"{(dryRun ? "To open" : "Opened")}: file {id}");
            }
        }

        await output.WriteLineAsync($"Checked: {results.Count}");
        await output.WriteLineAsync($"{(dryRun ? "To open" : "Opened")}: {results.Count(result => result == MissingCase.Opened)}");
        await output.WriteLineAsync($"Already there: {results.Count(result => result == MissingCase.AlreadyThere)}");
        await output.WriteLineAsync($"Not needed: {results.Count(result => result == MissingCase.NotNeeded)}");
        await output.WriteLineAsync($"Result: {(isComplete ? dryRun ? "ready" : "complete" : "INCOMPLETE")}");
        return isComplete;
    }

    /// <summary>Oldest first, so that the queue has the cases in the order of their files.</summary>
    private static async Task<List<Guid>> ListSubmittedAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var list = scope.ServiceProvider.GetRequiredService<ListCustomerFiles>();
        var ids = new List<Guid>();
        Guid? after = null;
        do
        {
            var page = (await list.ExecuteAsync(
                new CustomerFileListInput { Status = nameof(CustomerFileStatus.Submitted), After = after }, CancellationToken.None)).Value;
            ids.AddRange(page.Items.Select(file => file.Id));
            after = page.Next is null ? null : Guid.Parse(page.Next);
        }
        while (after is not null);

        ids.Reverse();
        return ids;
    }
}
