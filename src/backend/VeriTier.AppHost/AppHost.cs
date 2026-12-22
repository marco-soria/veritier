using Aspire.Hosting.Docker.Resources.ServiceNodes;
using Microsoft.Extensions.Configuration;

const string TenantIdKey = "Entra:TenantId";
const string DatabaseName = "veritier";
// Reserved for VeriTier on the VPS. The api trusts forwarded headers from this network only (ADR-0006).
const string Subnet = "10.91.0.0/24";
const string ApiPort = "8080";

var builder = DistributedApplication.CreateBuilder(args);
var publish = builder.ExecutionContext.IsPublishMode;

var api = builder.AddDotnetProject("api", "../VeriTier.Api/VeriTier.Api.csproj");

// Published: Entra is required. Locally: only when the AppHost secret store names a tenant.
if (publish || !string.IsNullOrWhiteSpace(builder.Configuration[TenantIdKey]))
{
    var tenantId = builder.AddParameterFromConfiguration("entra-tenant-id", TenantIdKey);
    var subdomain = builder.AddParameterFromConfiguration("entra-tenant-subdomain", "Entra:TenantSubdomain");
    var apiClientId = builder.AddParameterFromConfiguration("entra-api-client-id", "Entra:ApiClientId");
    api.WithEnvironment("Authentication__Schemes__Bearer__Authority",
            ReferenceExpression.Create($"https://{subdomain}.ciamlogin.com/{tenantId}/v2.0"))
        .WithEnvironment("Authentication__Schemes__Bearer__Audience", apiClientId);
}

if (publish)
{
    builder.AddDockerComposeEnvironment("compose")
        .WithDashboard(false)
        .ConfigureComposeFile(file =>
        {
            foreach (var network in file.Networks.Values)
            {
                network.Ipam = new Ipam { Config = [new Dictionary<string, string> { ["subnet"] = Subnet }] };
            }
        });

    // The database is on an external server, so the Compose file has no PostgreSQL service.
    api.WithReference(builder.AddConnectionString(DatabaseName))
        .WithEnvironment("ASPNETCORE_ENVIRONMENT", "Production")
        .WithEnvironment("ForwardedHeaders__KnownNetworks", Subnet)
        .PublishAsDockerComposeService((_, service) =>
        {
            service.Environment["HTTP_PORTS"] = ApiPort;
            service.Environment[$"ConnectionStrings__{DatabaseName}"] = "${VERITIER_DB_CONNECTION_STRING}";
            // The api adds the forwarded-headers middleware itself; this switch would run it a second time.
            service.Environment.Remove("ASPNETCORE_FORWARDEDHEADERS_ENABLED");
            service.Expose = [ApiPort];
            service.Restart = "unless-stopped";
        });
}
else
{
    var database = builder.AddPostgres("postgres")
        // The major version and Debian base of the platform's server, so collations match.
        .WithImageTag("18-trixie")
        .WithDataVolume()
        .AddDatabase(DatabaseName);
    api.WithReference(database).WaitFor(database).WithHttpHealthCheck("/health");
}

builder.Build().Run();
