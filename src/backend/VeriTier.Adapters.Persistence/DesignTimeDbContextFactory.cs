using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace VeriTier.Adapters.Persistence;

/// <summary>Lets <c>dotnet ef</c> build the model without starting the Api or reaching a database.</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<VeriTierDbContext>
{
    public VeriTierDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<VeriTierDbContext>().UseNpgsql().UseSnakeCaseNamingConvention().Options);
}
