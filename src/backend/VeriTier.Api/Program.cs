using VeriTier.Adapters.Persistence;
using VeriTier.Adapters.ScreeningLists;
using VeriTier.Api;
using VeriTier.Api.Endpoints;
using VeriTier.Api.Hosting;
using VeriTier.Api.Security;
using VeriTier.Application.Screening;

var mode = SeedCommand.Parse(args);
if (mode == StartMode.Usage)
{
    await Console.Error.WriteLineAsync(SeedCommand.Usage);
    return SeedCommand.WrongUsage;
}

var builder = WebApplication.CreateBuilder(mode == StartMode.Serve ? args : []);
if (mode != StartMode.Serve)
{
    // Advice about query plans, in the middle of the output that the owner reads.
    builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Query", LogLevel.Error);
}

builder.WebHost.ConfigureKestrel(options =>
{
    options.AddServerHeader = false;
    // No uploads (VT-D-016), so every body is a small JSON document.
    options.Limits.MaxRequestBodySize = 64 * 1024;
});
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddPersistence(builder.Configuration.GetConnectionString(PersistenceRegistration.ConnectionStringName));
builder.Services.AddSingleton<IScreeningListSource, EmbeddedScreeningListSource>();
builder.AddDocumentHasher();
builder.Services.AddUseCases();
builder.AddTelemetry();
builder.AddErrorHandling();
builder.AddTrustedForwardedHeaders();
builder.AddTokenAuthentication();
builder.AddRequestLimits();

await using var app = builder.Build();

if (mode != StartMode.Serve)
{
    return await SeedCommand.RunAsync(app.Services, mode == StartMode.SeedDryRun, Console.Out);
}

app.UseForwardedHeaders();
app.UseErrorHandling();
app.UseAuthentication();
// After authentication so the user is known; before authorization so rejected requests count too.
app.UseRateLimiter();
app.UseAuthorization();

app.MapHealthEndpoints();
app.MapVersionEndpoint();
app.MapMeEndpoint();
app.MapCustomerFileEndpoints();
app.MapScreeningListEndpoints();
app.MapRiskPolicyEndpoint();
app.MapDevelopmentSignIn();

await app.Services.MigrateDatabaseAsync(app.Lifetime.ApplicationStopping);
await app.RunAsync();
return 0;
