using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using VeriTier.Application.Retention;
using VeriTier.Domain.Cases;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Decisions;
using VeriTier.Domain.Retention;
using VeriTier.Domain.Reviews;
using VeriTier.Domain.RiskScoring;
using VeriTier.Domain.Screening;

namespace VeriTier.Adapters.Persistence;

/// <summary>
/// <c>VACUUM (ANALYZE)</c> on the tables that an erasure touches (ADR-0022). With <c>INDEX_CLEANUP ON</c>: by itself PostgreSQL skips the
/// indexes when few rows are dead, and one erasure is that case.
/// </summary>
internal sealed partial class ErasedDataCleaner(
    NpgsqlDataSource dataSource, IServiceScopeFactory scopes, ILogger<ErasedDataCleaner> logger) : IErasedDataCleaner
{
    private const int TimeoutSeconds = 60;

    private static readonly Type[] _erased =
    [
        typeof(CustomerFile), typeof(ScreeningRun), typeof(RiskAssessment), typeof(ReviewCase), typeof(CustomerFileDecision),
        typeof(FileReview), typeof(FileComparison), typeof(FileClosure),
    ];

    private readonly Lazy<string[]> _tables = new(() => ReadTables(scopes));

    // PostgreSQL writes the time at the end of a VACUUM, and not when it was refused, which is only a warning. After a crash it has no
    // time, and the cleanup runs once more.
    public async Task<bool> IsPendingAsync(CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            SELECT EXISTS (
                SELECT FROM pg_stat_user_tables
                WHERE relid = ANY (SELECT name::regclass FROM unnest($1) AS name)
                    AND COALESCE(last_vacuum, '-infinity') < (SELECT max(erased_at) FROM file_erasures))
            """);
        command.Parameters.Add(new NpgsqlParameter<string[]> { TypedValue = _tables.Value });
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    public async Task CleanIfPendingAsync(bool hasErased)
    {
        try
        {
            if (!hasErased && !await IsPendingAsync(CancellationToken.None))
            {
                return;
            }

            await using var connection = await dataSource.OpenConnectionAsync();
            // ANALYZE leaves the statistics of an empty table as they were, with the values of the last customer. Before the VACUUM, so that
            // its time also stands for this.
            foreach (var table in _tables.Value)
            {
                await ExecuteAsync(connection, $"""
                    SELECT pg_clear_attribute_stats(schemaname::text, tablename::text, attname::text, inherited)
                    FROM pg_stats WHERE schemaname = current_schema() AND tablename = '{table}' AND NOT EXISTS (SELECT FROM "{table}")
                    """);
            }

            await ExecuteAsync(connection, $"VACUUM (ANALYZE, INDEX_CLEANUP ON) {string.Join(", ", _tables.Value.Select(table => $"\"{table}\""))}");
            if (await IsPendingAsync(CancellationToken.None))
            {
                LogNotCleaned(logger, "Refused");
            }
        }
        catch (Exception exception) when (exception is NpgsqlException or TimeoutException)
        {
            // Without the message: nothing here has a value, and it stays so.
            LogNotCleaned(logger, (exception as PostgresException)?.SqlState ?? exception.GetType().Name);
        }
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql)
    {
#pragma warning disable CA2100 // Every name comes from the model.
        await using var command = new NpgsqlCommand(sql, connection) { CommandTimeout = TimeoutSeconds };
#pragma warning restore CA2100
        await command.ExecuteNonQueryAsync();
    }

    private static string[] ReadTables(IServiceScopeFactory scopes)
    {
        using var scope = scopes.CreateScope();
        var model = scope.ServiceProvider.GetRequiredService<VeriTierDbContext>().Model;
        return [.. model.GetEntityTypes().Where(type => _erased.Contains(RootOf(type).ClrType)).Select(type => type.GetTableName()!).Distinct()];
    }

    private static IEntityType RootOf(IEntityType type) =>
        type.FindOwnership() is { } ownership ? RootOf(ownership.PrincipalEntityType) : type;

    [LoggerMessage(Level = LogLevel.Warning, Message = "The cleanup after an erasure did not finish ({Reason}). The next erasure repeats it.")]
    private static partial void LogNotCleaned(ILogger logger, string reason);
}
