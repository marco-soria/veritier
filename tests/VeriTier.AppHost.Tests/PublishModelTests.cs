using System.Globalization;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Docker;
using Aspire.Hosting.JavaScript;
using Aspire.Hosting.Testing;
using Microsoft.Extensions.DependencyInjection;
using YamlDotNet.Serialization;

namespace VeriTier.AppHost.Tests;

public sealed class PublishModelTests
{
    [Fact]
    public async Task Model_Publish_HasTheApiAndWebAndNoDatabase()
    {
        var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.VeriTier_AppHost>(
            ["--operation", "publish"], TestContext.Current.CancellationToken);
        await using var app = await builder.BuildAsync(TestContext.Current.CancellationToken);
        var resources = app.Services.GetRequiredService<DistributedApplicationModel>().Resources;

        Assert.False(Assert.Single(resources.OfType<DockerComposeEnvironmentResource>()).DashboardEnabled);
        Assert.Equal("web", Assert.Single(resources.OfType<ContainerResource>()).Name);
        Assert.Equal(["api", "web"], resources.OfType<IComputeResource>().Select(resource => resource.Name));
    }

    [Fact]
    public async Task Model_RunWithoutTenant_HasPostgresAndNoEntraParameters()
    {
        // Blank, so the owner's secret store cannot switch Entra on for this test.
        var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.VeriTier_AppHost>(
            ["Entra:TenantId="], TestContext.Current.CancellationToken);
        await using var app = await builder.BuildAsync(TestContext.Current.CancellationToken);
        var resources = app.Services.GetRequiredService<DistributedApplicationModel>().Resources;

        Assert.Single(resources.OfType<PostgresServerResource>());
        Assert.DoesNotContain(resources, resource => resource.Name.StartsWith("entra-", StringComparison.Ordinal));

        var web = resources.OfType<ViteAppResource>().Single();
        // Entra redirects to this exact address.
        var endpoint = Assert.Single(web.Annotations.OfType<EndpointAnnotation>());
        Assert.Equal((5173, 5173, false), (endpoint.Port, endpoint.TargetPort, endpoint.IsProxied));
        var environment = await EnvironmentNamesAsync(web, app.Services);
        Assert.Contains("API_URL", environment);
        Assert.DoesNotContain(environment, name => name.StartsWith("ENTRA_", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Model_RunWithTenant_GivesTheWebAppItsEntraSettings()
    {
        var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.VeriTier_AppHost>(
            [
                "Entra:TenantId=00000000-0000-4000-8000-0000000000e1",
                "Entra:TenantSubdomain=example",
                "Entra:ApiClientId=00000000-0000-4000-8000-0000000000a1",
                "Entra:WebClientId=00000000-0000-4000-8000-0000000000b1",
            ],
            TestContext.Current.CancellationToken);
        await using var app = await builder.BuildAsync(TestContext.Current.CancellationToken);
        var web = app.Services.GetRequiredService<DistributedApplicationModel>().Resources
            .OfType<ViteAppResource>().Single();

        var environment = await EnvironmentNamesAsync(web, app.Services);
        Assert.Equal(
            ["ENTRA_API_SCOPE", "ENTRA_AUTHORITY", "ENTRA_CLIENT_ID"],
            environment.Where(name => name.StartsWith("ENTRA_", StringComparison.Ordinal)).Order());
    }

    [Fact]
    public void ComposeFile_Committed_MatchesTheDeploymentContract()
    {
        var file = new Deserializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(ComposePath()));

        var services = Map(file["services"]);
        Assert.Equal(["api", "web"], services.Keys.Order());
        foreach (var service in services.Values.Select(Map))
        {
            Assert.False(service.ContainsKey("ports"));
            Assert.False(service.ContainsKey("labels"));
            Assert.Equal(["8080"], List(service["expose"]));
            Assert.Equal("unless-stopped", service["restart"]);
        }

        var web = Map(services["web"]);
        Assert.Equal("api", Assert.Single(Map(web["depends_on"])).Key);
        var webEnvironment = Map(web["environment"]);
        Assert.Equal("${ENTRA_WEB_CLIENT_ID}", webEnvironment["ENTRA_CLIENT_ID"]);
        Assert.Equal(
            "https://${ENTRA_TENANT_SUBDOMAIN}.ciamlogin.com/${ENTRA_TENANT_ID}", webEnvironment["ENTRA_AUTHORITY"]);
        Assert.Equal("api://${ENTRA_API_CLIENT_ID}/access_as_user", webEnvironment["ENTRA_API_SCOPE"]);
        Assert.Equal("${TRUSTED_PROXY_CIDR:-}", webEnvironment["TRUSTED_PROXY_CIDR"]);

        var api = Map(services["api"]);
        var environment = Map(api["environment"]);
        Assert.False(environment.ContainsKey("ASPNETCORE_FORWARDEDHEADERS_ENABLED"));
        Assert.Equal("Production", environment["ASPNETCORE_ENVIRONMENT"]);
        Assert.Equal("8080", environment["HTTP_PORTS"]);
        Assert.Equal("10.91.0.0/24", environment["ForwardedHeaders__KnownNetworks"]);
        Assert.Equal("${VERITIER_DB_CONNECTION_STRING}", environment["ConnectionStrings__veritier"]);
        Assert.Equal("${VERITIER_DOCUMENT_HASH_KEY}", environment["DocumentHash__Key"]);
        Assert.Equal("${ENTRA_API_CLIENT_ID}", environment["Authentication__Schemes__Bearer__Audience"]);
        Assert.Equal(
            "https://${ENTRA_TENANT_SUBDOMAIN}.ciamlogin.com/${ENTRA_TENANT_ID}/v2.0",
            environment["Authentication__Schemes__Bearer__Authority"]);

        var network = Map(Assert.Single(Map(file["networks"])).Value);
        var range = Map(Assert.Single((List<object>)Map(network["ipam"])["config"]));
        Assert.Equal("10.91.0.0/24", range["subnet"]);
    }

    // The names only: values such as the api's address exist once the app runs.
    private static async Task<IReadOnlyCollection<string>> EnvironmentNamesAsync(
        ViteAppResource resource, IServiceProvider services)
    {
        var context = new EnvironmentCallbackContext(
            new DistributedApplicationExecutionContext(
                new DistributedApplicationExecutionContextOptions(DistributedApplicationOperation.Run)
                {
                    Services = services,
                }),
            resource,
            cancellationToken: TestContext.Current.CancellationToken);
        foreach (var annotation in resource.Annotations.OfType<EnvironmentCallbackAnnotation>())
        {
            await annotation.Callback(context);
        }

        return context.EnvironmentVariables.Keys;
    }

    private static Dictionary<string, object> Map(object node) =>
        ((Dictionary<object, object>)node).ToDictionary(
            entry => Convert.ToString(entry.Key, CultureInfo.InvariantCulture)!, entry => entry.Value);

    private static IEnumerable<string> List(object node) =>
        ((List<object>)node).Select(item => Convert.ToString(item, CultureInfo.InvariantCulture)!);

    private static string ComposePath()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "VeriTier.slnx")))
        {
            directory = directory.Parent ?? throw new InvalidOperationException("VeriTier.slnx was not found.");
        }

        return Path.Combine(directory.FullName, "deploy", "compose", "docker-compose.yaml");
    }
}
