using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using VeriTier.Application;
using VeriTier.Application.CustomerFiles;
using VeriTier.Application.RiskScoring;
using VeriTier.Application.Screening;

namespace VeriTier.Adapters.Persistence;

public static class PersistenceRegistration
{
    public const string ConnectionStringName = "veritier";

    /// <summary>One data source, the context, the ports it implements and a database health check. A bad connection string stops the start.</summary>
    public static IServiceCollection AddPersistence(this IServiceCollection services, string? connectionString)
    {
        var dataSourceConnectionString = Validate(connectionString);
        // The container owns the data source and disposes it.
        services.AddSingleton(_ => NpgsqlDataSource.Create(dataSourceConnectionString));
        services.AddDbContext<VeriTierDbContext>((provider, options) => options
            .UseNpgsql(provider.GetRequiredService<NpgsqlDataSource>())
            .UseSnakeCaseNamingConvention()
            .EnableSensitiveDataLogging(false));
        services.AddScoped<ICustomerFileRepository, CustomerFileRepository>();
        services.AddScoped<ICustomerFileQueries, CustomerFileQueries>();
        services.AddScoped<IScreeningListRepository, ScreeningListRepository>();
        services.AddScoped<IScreeningListQueries, ScreeningListQueries>();
        services.AddScoped<IAssessmentRepository, AssessmentRepository>();
        services.AddScoped<IAssessmentQueries, AssessmentQueries>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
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
            return new NpgsqlConnectionStringBuilder(connectionString)
            {
                // Error detail can carry row values.
                IncludeErrorDetail = false,
                // Signs in with a password. Trying Kerberos in an image without it writes plain text among the JSON logs.
                GssEncryptionMode = GssEncryptionMode.Disable,
            }.ConnectionString;
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException or InvalidCastException)
        {
            throw new InvalidOperationException(
                $"'ConnectionStrings:{ConnectionStringName}' is not a valid PostgreSQL connection string.");
        }
    }
}
