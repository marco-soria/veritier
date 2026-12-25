using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using VeriTier.Application;
using VeriTier.Application.Audit;
using VeriTier.Application.Cases;
using VeriTier.Application.Comparisons;
using VeriTier.Application.CustomerFiles;
using VeriTier.Application.Decisions;
using VeriTier.Application.Retention;
using VeriTier.Application.Reviews;
using VeriTier.Application.RiskScoring;
using VeriTier.Application.Screening;

namespace VeriTier.Adapters.Persistence;

public static class PersistenceRegistration
{
    public const string ConnectionStringName = "veritier";

    /// <summary>
    /// The server is shared with other apps and its connections are few, so the 100 of Npgsql are too many. The platform allows 20 for
    /// each process, and <see cref="DatabaseProbe"/> takes one outside the pool. The seed command is a second process with a pool of its own.
    /// </summary>
    private const int DefaultMaxPoolSize = 20 - DatabaseProbe.Connections;

    /// <summary>
    /// Npgsql has 15 and 30 seconds. When a command gets no answer, Npgsql tries to cancel it over a second connection, so a database that
    /// hangs takes both times together.
    /// </summary>
    private const int DefaultConnectSeconds = 5;

    private const int DefaultCommandSeconds = 10;

    /// <summary>One data source, the context, the ports it implements and a database health check. A bad connection string stops the start.</summary>
    public static IServiceCollection AddPersistence(this IServiceCollection services, string? connectionString)
    {
        var dataSourceConnectionString = Validate(connectionString);
        // The container owns the data source and disposes it.
        services.AddSingleton(_ => NpgsqlDataSource.Create(dataSourceConnectionString));
        services.AddSingleton<FailureInterceptor>();
        services.AddDbContext<VeriTierDbContext>((provider, options) => options
            .UseNpgsql(provider.GetRequiredService<NpgsqlDataSource>())
            .UseSnakeCaseNamingConvention()
            .EnableSensitiveDataLogging(false)
            // FailureInterceptor writes them.
            .ConfigureWarnings(warnings => warnings.Ignore(
                RelationalEventId.ConnectionError, RelationalEventId.CommandError, RelationalEventId.TransactionError,
                CoreEventId.QueryIterationFailed, CoreEventId.SaveChangesFailed))
            .AddInterceptors(provider.GetRequiredService<FailureInterceptor>()));
        services.AddScoped<ICustomerFileRepository, CustomerFileRepository>();
        services.AddScoped<ICustomerFileQueries, CustomerFileQueries>();
        services.AddScoped<IScreeningListRepository, ScreeningListRepository>();
        services.AddScoped<IScreeningListQueries, ScreeningListQueries>();
        services.AddScoped<IAssessmentRepository, AssessmentRepository>();
        services.AddScoped<IAssessmentQueries, AssessmentQueries>();
        services.AddScoped<IReviewCaseRepository, ReviewCaseRepository>();
        services.AddScoped<IReviewCaseQueries, ReviewCaseQueries>();
        services.AddScoped<IDecisionRepository, DecisionRepository>();
        services.AddScoped<IDecisionQueries, DecisionQueries>();
        services.AddScoped<IReviewRepository, ReviewRepository>();
        services.AddScoped<IReviewQueries, ReviewQueries>();
        services.AddScoped<IComparisonRepository, ComparisonRepository>();
        services.AddScoped<IComparisonQueries, ComparisonQueries>();
        services.AddScoped<IClosureRepository, ClosureRepository>();
        services.AddScoped<IErasureRepository, ErasureRepository>();
        services.AddScoped<IRetentionQueries, RetentionQueries>();
        services.AddSingleton<IErasedDataCleaner, ErasedDataCleaner>();
        services.AddScoped<IAuditSnapshotSource, AuditSnapshotSource>();
        services.AddScoped<IAuditQueries, AuditQueries>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        // Not CanConnectAsync, which waits as long as any request and does not stop when it is cancelled.
        var probe = new DatabaseProbe(dataSourceConnectionString);
        services.AddHealthChecks().AddDbContextCheck<VeriTierDbContext>("database", customTestQuery: (_, _) => probe.CanConnectAsync());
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
            var builder = new NpgsqlConnectionStringBuilder(connectionString)
            {
                // Error detail can carry row values.
                IncludeErrorDetail = false,
                // Signs in with a password. Trying Kerberos in an image without it writes plain text among the JSON logs.
                GssEncryptionMode = GssEncryptionMode.Disable,
            };
            // True only for what the string sets, under any of its names.
            if (!builder.ShouldSerialize("Maximum Pool Size"))
            {
                builder.MaxPoolSize = DefaultMaxPoolSize;
            }

            if (!builder.ShouldSerialize("Timeout"))
            {
                builder.Timeout = DefaultConnectSeconds;
            }

            if (!builder.ShouldSerialize("Command Timeout"))
            {
                builder.CommandTimeout = DefaultCommandSeconds;
            }

            return builder.ConnectionString;
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException or InvalidCastException)
        {
            throw new InvalidOperationException(
                $"'ConnectionStrings:{ConnectionStringName}' is not a valid PostgreSQL connection string.");
        }
    }
}
