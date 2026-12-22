using VeriTier.Api.Hosting;

namespace VeriTier.UnitTests;

public sealed class HostingTests
{
    [Theory]
    [InlineData(null, new string[0])]
    [InlineData(" ", new string[0])]
    [InlineData("10.91.0.0/24", new[] { "10.91.0.0/24" })]
    [InlineData(" 10.91.0.0/24 , 2001:db8::/32,", new[] { "10.91.0.0/24", "2001:db8::/32" })]
    public void ParseNetworks_ValidList_ReturnsEveryRange(string? value, string[] expected) =>
        Assert.Equal(expected, TrustedForwardedHeaders.ParseNetworks(value).Select(network => network.ToString()));

    [Theory]
    [InlineData("10.91.0.0")]
    [InlineData("10.91.0.0/33")]
    [InlineData("10.91.0.0/24;10.92.0.0/24")]
    [InlineData("10.91.0.0/24,proxy")]
    public void ParseNetworks_BadEntry_ThrowsNamingTheKeyNotTheValue(string value)
    {
        var exception = Assert.Throws<InvalidOperationException>(() => TrustedForwardedHeaders.ParseNetworks(value));

        Assert.Contains(TrustedForwardedHeaders.KnownNetworksKey, exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(value, exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    [InlineData(999, 1)]
    [InlineData(1000, 1)]
    [InlineData(1001, 2)]
    [InlineData(59_999, 60)]
    [InlineData(60_000, 60)]
    public void RetryAfterSeconds_Delay_RoundsUpToAtLeastOne(int milliseconds, int expected) =>
        Assert.Equal(expected, RequestLimits.RetryAfterSeconds(TimeSpan.FromMilliseconds(milliseconds)));
}
