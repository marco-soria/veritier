using Microsoft.AspNetCore.HttpOverrides;

namespace VeriTier.Api.Hosting;

/// <summary>Which peers may state the client's address and scheme: the configured networks, or loopback when none is set.</summary>
internal static class TrustedForwardedHeaders
{
    public const string KnownNetworksKey = "ForwardedHeaders:KnownNetworks";

    public static void AddTrustedForwardedHeaders(this IHostApplicationBuilder builder)
    {
        // Parsed here so a bad value stops the start.
        var networks = ParseNetworks(builder.Configuration[KnownNetworksKey]);
        if (networks.Length == 0)
        {
            networks = ParseNetworks("127.0.0.0/8,::1/128");
        }

        // Last word on the lists, in full: ASPNETCORE_FORWARDEDHEADERS_ENABLED clears them, and empty lists trust everyone.
        builder.Services.PostConfigure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            // Only the entry the trusted proxy appended; anything before it was written by the client.
            options.ForwardLimit = 1;
            options.KnownProxies.Clear();
            options.KnownIPNetworks.Clear();
            foreach (var network in networks)
            {
                options.KnownIPNetworks.Add(network);
            }
        });
    }

    /// <summary>Comma-separated CIDR ranges. The error names the key, not the value.</summary>
    internal static System.Net.IPNetwork[] ParseNetworks(string? value) =>
        [.. (value ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(entry => System.Net.IPNetwork.TryParse(entry, out var network)
                ? network
                : throw new InvalidOperationException(
                    $"'{KnownNetworksKey}' must be a comma-separated list of CIDR ranges such as 192.0.2.0/24."))];
}
