using Npgsql;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(VeriTier.Api.IntegrationTests.PostgresFixture))]

namespace VeriTier.Api.IntegrationTests;

/// <summary>One PostgreSQL server for the assembly. Tests that look at the schema create their own database on it.</summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    // postgres:18-trixie on 2026-12-22: Debian, like the platform's server, so collations match.
    public const string Image =
        "postgres:18-trixie@sha256:5bf055c7e002b432aea71501b03b09c53097f68e4456a87529efb48637fae579";

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder(Image).Build();

    public string ConnectionString => _postgres.GetConnectionString();

    public async ValueTask InitializeAsync()
    {
        // PastFiles brings its own database. The containers of this one would end after the command, while a browser is open: on Linux that
        // changes the network, and Chromium cancels its requests.
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(PastFiles.Variable)))
        {
            await _postgres.StartAsync();
        }
    }

    public async ValueTask DisposeAsync() => await _postgres.DisposeAsync();

    public async Task<string> CreateDatabaseAsync()
    {
        var name = $"veritier_{Guid.NewGuid():N}";
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var create = new NpgsqlCommand($"CREATE DATABASE {name}", connection);
        await create.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        return new NpgsqlConnectionStringBuilder(ConnectionString) { Database = name }.ConnectionString;
    }
}
