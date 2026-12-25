using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using VeriTier.Adapters.Persistence;

namespace VeriTier.UnitTests;

public sealed class PersistenceRegistrationTests
{
    [Theory]
    // One of the 20 is for /health.
    [InlineData("", 19)]
    [InlineData(";Maximum Pool Size=7", 7)]
    // The default of Npgsql, but written down.
    [InlineData(";Maximum Pool Size=100", 100)]
    [InlineData(";MaxPoolSize=7", 7)]
    [InlineData(";maxpoolsize=100", 100)]
    public async Task AddPersistence_PoolSize_IsNineteenUnlessTheConnectionStringSaysAnother(string setting, int expected)
    {
        await using var services = new ServiceCollection()
            .AddPersistence("Host=synthetic.invalid;Database=synthetic" + setting).BuildServiceProvider();

        var used = new NpgsqlConnectionStringBuilder(services.GetRequiredService<NpgsqlDataSource>().ConnectionString);

        Assert.Equal(expected, used.MaxPoolSize);
    }

    [Theory]
    [InlineData("", 5, 10)]
    [InlineData(";Timeout=7", 7, 10)]
    // The defaults of Npgsql, but written down.
    [InlineData(";Timeout=15;Command Timeout=30", 15, 30)]
    [InlineData(";CommandTimeout=0", 5, 0)]
    public async Task AddPersistence_TimeLimits_AreShortUnlessTheConnectionStringSaysOthers(string setting, int connect, int command)
    {
        await using var services = new ServiceCollection()
            .AddPersistence("Host=synthetic.invalid;Database=synthetic" + setting).BuildServiceProvider();

        var used = new NpgsqlConnectionStringBuilder(services.GetRequiredService<NpgsqlDataSource>().ConnectionString);

        Assert.Equal((connect, command), (used.Timeout, used.CommandTimeout));
    }
}
