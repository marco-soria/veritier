using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using VeriTier.Adapters.Persistence;

namespace VeriTier.UnitTests;

public sealed class PersistenceRegistrationTests
{
    [Theory]
    [InlineData("", 20)]
    [InlineData(";Maximum Pool Size=7", 7)]
    // The default of Npgsql, but written down.
    [InlineData(";Maximum Pool Size=100", 100)]
    [InlineData(";MaxPoolSize=7", 7)]
    [InlineData(";maxpoolsize=100", 100)]
    public async Task AddPersistence_PoolSize_IsTwentyUnlessTheConnectionStringSaysAnother(string setting, int expected)
    {
        await using var services = new ServiceCollection()
            .AddPersistence("Host=synthetic.invalid;Database=synthetic" + setting).BuildServiceProvider();

        var used = new NpgsqlConnectionStringBuilder(services.GetRequiredService<NpgsqlDataSource>().ConnectionString);

        Assert.Equal(expected, used.MaxPoolSize);
    }
}
