using System.Globalization;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Docker;
using Aspire.Hosting.Testing;
using Microsoft.Extensions.DependencyInjection;
using YamlDotNet.Serialization;

namespace VeriTier.AppHost.Tests;

public sealed class PublishModelTests
{
    [Fact]
    public async Task Model_Publish_HasTheApiAndNoDatabaseContainer()
    {
        var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.VeriTier_AppHost>(
            ["--operation", "publish"], TestContext.Current.CancellationToken);
        await using var app = await builder.BuildAsync(TestContext.Current.CancellationToken);
        var resources = app.Services.GetRequiredService<DistributedApplicationModel>().Resources;

        Assert.False(Assert.Single(resources.OfType<DockerComposeEnvironmentResource>()).DashboardEnabled);
        Assert.Empty(resources.OfType<ContainerResource>());
        Assert.Equal(["api"], resources.OfType<IComputeResource>().Select(resource => resource.Name));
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
    }

    [Fact]
    public void ComposeFile_Committed_MatchesTheDeploymentContract()
    {
        var file = new Deserializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(ComposePath()));

        var service = Assert.Single(Map(file["services"]));
        Assert.Equal("api", service.Key);
        var api = Map(service.Value);
        Assert.False(api.ContainsKey("ports"));
        Assert.False(api.ContainsKey("labels"));
        Assert.Equal(["8080"], List(api["expose"]));
        Assert.Equal("unless-stopped", api["restart"]);

        var environment = Map(api["environment"]);
        Assert.False(environment.ContainsKey("ASPNETCORE_FORWARDEDHEADERS_ENABLED"));
        Assert.Equal("Production", environment["ASPNETCORE_ENVIRONMENT"]);
        Assert.Equal("8080", environment["HTTP_PORTS"]);
        Assert.Equal("10.91.0.0/24", environment["ForwardedHeaders__KnownNetworks"]);
        Assert.Equal("${VERITIER_DB_CONNECTION_STRING}", environment["ConnectionStrings__veritier"]);
        Assert.Equal("${ENTRA_API_CLIENT_ID}", environment["Authentication__Schemes__Bearer__Audience"]);
        Assert.Equal(
            "https://${ENTRA_TENANT_SUBDOMAIN}.ciamlogin.com/${ENTRA_TENANT_ID}/v2.0",
            environment["Authentication__Schemes__Bearer__Authority"]);

        var network = Map(Assert.Single(Map(file["networks"])).Value);
        var range = Map(Assert.Single((List<object>)Map(network["ipam"])["config"]));
        Assert.Equal("10.91.0.0/24", range["subnet"]);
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
