using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace VeriTier.Adapters.Persistence;

public static class PersistenceRegistration
{
    public const string ConnectionStringName = "veritier";

    /// <summary>One data source, the context and a database health check. A bad connection string stops the start.</summary>
    public static IServiceCollection AddPersistence(this IServiceCollection services, string? connectionString)
    {
        var dataSourceConnectionString = Validate(connectionString);
        // The container owns the data source and disposes it.
        services.AddSingleton(_ => NpgsqlDataSource.Create(dataSourceConnectionString));
        services.AddDbContext<VeriTierDbContext>((provider, options) => options
            .UseNpgsql(provider.GetRequiredService<NpgsqlDataSource>())
            .UseSnakeCaseNamingConvention()
            .EnableSensitiveDataLogging(false));
        services.AddHealthChecks().AddDbContextCheck<VeriTierDbContext>("database");
        return services;
    }

    // The messages name the key, never the value. Parser errors can quote part of a password, so they are not chained.
    private static string Validate(string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException($"'ConnectionStrings:{ConnectionStringName}' is missing.");
        }

        try
        {
            // Error detail can carry row values.
            return new NpgsqlConnectionStringBuilder(connectionString) { IncludeErrorDetail = false }.ConnectionString;
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException or InvalidCastException)
        {
            throw new InvalidOperationException(
                $"'ConnectionStrings:{ConnectionStringName}' is not a valid PostgreSQL connection string.");
        }
    }
}
