using System.Net;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace VeriTier.Api.IntegrationTests;

/// <summary>
/// The Api with its own configuration files. Outside Development it has an authority whose metadata is replaced by
/// <see cref="TestTokens"/>; Development uses the development issuer unless a test sets an authority.
/// </summary>
internal sealed class ApiFactory(
    string? connectionString, string environment = "Production", IPAddress? peer = null, Dictionary<string, string>? settings = null)
    : WebApplicationFactory<Program>
{
    /// <summary>One key per run. Development has its own in <c>appsettings.Development.json</c>.</summary>
    private static readonly string _documentHashKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    public Action<IServiceCollection>? ConfigureServices { get; init; }

    /// <summary>Stands in for the authority's metadata document, so nothing is fetched.</summary>
    public static void UseTestSigningKey(IServiceCollection services)
    {
        var metadata = new OpenIdConnectConfiguration { Issuer = TestTokens.Authority };
        metadata.SigningKeys.Add(TestTokens.SigningKey);
        services.Configure<JwtBearerOptions>(
            JwtBearerDefaults.AuthenticationScheme, options => options.Configuration = metadata);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        builder.UseSetting("ConnectionStrings:veritier", connectionString ?? string.Empty);
        var external = environment != "Development";
        builder.UseSetting("Authentication:Schemes:Bearer:Authority", external ? TestTokens.Authority : string.Empty);
        builder.UseSetting("Authentication:Schemes:Bearer:Audience", external ? TestTokens.Audience : string.Empty);
        if (external)
        {
            builder.UseSetting("DocumentHash:Key", _documentHashKey);
        }

        foreach (var (key, value) in settings ?? [])
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureTestServices(services =>
        {
            if (external)
            {
                UseTestSigningKey(services);
            }

            // First, so the peer address is set before any middleware the platform adds.
            services.Insert(0, ServiceDescriptor.Transient<IStartupFilter>(_ => new TestRoutes(peer)));
            ConfigureServices?.Invoke(services);
        });
    }
}

/// <summary>
/// Test-only paths behind the Api's own pipeline, for signed-in callers, and the address requests appear to come from.
/// They are middleware, not endpoints, so the endpoint policy test sees the Api's endpoints alone.
/// </summary>
internal sealed class TestRoutes(IPAddress? peer) : IStartupFilter
{
    public const string Throw = "/__tests/throw";
    public const string ThrowLate = "/__tests/throw-late";
    public const string ReadBody = "/__tests/read-body";
    public const string Log = "/__tests/log";

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        if (peer is not null)
        {
            app.Use((context, following) =>
            {
                context.Connection.RemoteIpAddress = peer;
                return following(context);
            });
        }

        app.Use(DescribedAnswers.CheckAsync);
        next(app);
        app.Use(async (HttpContext context, RequestDelegate following) =>
        {
            switch (context.Request.Path.Value)
            {
                case Throw:
                    throw new InvalidOperationException(await ReadAsync(context));
                case ThrowLate:
                    var message = await ReadAsync(context);
                    await context.Response.WriteAsync("started");
                    await context.Response.Body.FlushAsync();
                    throw new InvalidOperationException(message);
                case ReadBody:
                    await ReadAsync(context);
                    break;
                case Log:
#pragma warning disable CA1848, CA2254 // Leaks on purpose: the control for the leak detector.
                    context.RequestServices.GetRequiredService<ILogger<TestRoutes>>().LogWarning(await ReadAsync(context));
#pragma warning restore CA1848, CA2254
                    break;
                default:
                    await following(context);
                    break;
            }
        });
    };

    private static async Task<string> ReadAsync(HttpContext context)
    {
        using var reader = new StreamReader(context.Request.Body);
        return await reader.ReadToEndAsync(context.RequestAborted);
    }
}
