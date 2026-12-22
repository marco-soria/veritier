using Microsoft.EntityFrameworkCore;

namespace VeriTier.Adapters.Persistence;

public sealed class VeriTierDbContext(DbContextOptions<VeriTierDbContext> options) : DbContext(options);
