using VeriTier.Adapters.DemoData;

namespace VeriTier.Api;

/// <summary>What the program was asked to do. Without a command it serves the api.</summary>
internal enum StartMode
{
    Serve,
    Seed,
    SeedDryRun,
    OpenCases,
    OpenCasesDryRun,
    Usage,
}

/// <summary>The command <c>seed</c>: demo data, once, without opening a port (ADR-0015).</summary>
internal static class SeedCommand
{
    public const int Incomplete = 1;
    public const int WrongUsage = 2;

    public const string Usage = """
        Usage:
          dotnet VeriTier.Api.dll                          Serves the api. Settings can follow as --key=value.
          dotnet VeriTier.Api.dll seed [--dry-run]         Creates the demo customers and ends.
          dotnet VeriTier.Api.dll open-cases [--dry-run]   Opens the cases that submitted files are missing and ends.
        A dry run writes nothing.
        """;

    /// <summary>
    /// Anything unknown is refused: a second api started by mistake would run the migrations. The test host passes its
    /// settings as <c>--key=value</c>.
    /// </summary>
    public static StartMode Parse(string[] args) => args switch
    {
        ["seed"] => StartMode.Seed,
        ["seed", "--dry-run"] => StartMode.SeedDryRun,
        ["open-cases"] => StartMode.OpenCases,
        ["open-cases", "--dry-run"] => StartMode.OpenCasesDryRun,
        _ when args.All(argument => argument.StartsWith("--", StringComparison.Ordinal) && argument.IndexOf('=', StringComparison.Ordinal) > 2)
            => StartMode.Serve,
        _ => StartMode.Usage,
    };

    /// <summary>It does not migrate: the api that is running did.</summary>
    public static Task<int> RunAsync(IServiceProvider services, bool dryRun, TextWriter output)
    {
        var seeder = new DemoDataSeeder(
            async work =>
            {
                await using var scope = services.CreateAsyncScope();
                await work(ActivatorUtilities.CreateInstance<DemoUseCases>(scope.ServiceProvider));
            },
            services.GetRequiredService<TimeProvider>(),
            output);
        return EndAsync(output, () => seeder.RunAsync(dryRun, CancellationToken.None));
    }

    /// <summary>Runs a command to its exit code. False is incomplete.</summary>
    public static async Task<int> EndAsync(TextWriter output, Func<Task<bool>> run)
    {
        try
        {
            return await run() ? 0 : Incomplete;
        }
#pragma warning disable CA1031 // The end of the program. The type only: a message could carry a value.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            await output.WriteLineAsync($"Stopped by an unexpected {exception.GetType().Name}. Run it again to complete it.");
            return Incomplete;
        }
    }
}
