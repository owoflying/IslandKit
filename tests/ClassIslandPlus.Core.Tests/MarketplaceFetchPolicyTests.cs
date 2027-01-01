using System.Text.Json;
using ClassIslandPlus.Core.Marketplace;
using Xunit;

namespace ClassIslandPlus.Core.Tests;

public class MarketplaceFetchPolicyTests
{
    [Fact]
    public void GetIndexPageUrls_returns_homepage_with_cache_buster()
    {
        IReadOnlyList<string> urls = MarketplaceFetchPolicy.GetIndexPageUrls("https://ccipx.minisvc.com", "123");

        Assert.Single(urls);
        Assert.Equal("https://ccipx.minisvc.com/?time=123", urls[0]);
        Assert.Equal("https://ccipx.minisvc.com/", MarketplaceFetchPolicy.GetIndexPageUrls("https://ccipx.minisvc.com/")[0]);
    }

    [Fact]
    public void Retry_delays_increase_and_are_capped()
    {
        Assert.Equal(0, MarketplaceFetchPolicy.GetRetryDelayMs(-1));
        Assert.Equal(400, MarketplaceFetchPolicy.GetRetryDelayMs(0));
        Assert.Equal(800, MarketplaceFetchPolicy.GetRetryDelayMs(1));
        Assert.Equal(1600, MarketplaceFetchPolicy.GetRetryDelayMs(2));
        Assert.Equal(5000, MarketplaceFetchPolicy.GetRetryDelayMs(10));
    }

    [Fact]
    public void ShouldRetry_stops_after_max_attempts_or_on_cancellation()
    {
        Assert.True(MarketplaceFetchPolicy.ShouldRetry(0, false, true));
        Assert.True(MarketplaceFetchPolicy.ShouldRetry(1, false, false));
        Assert.False(MarketplaceFetchPolicy.ShouldRetry(2, false, true));
        Assert.False(MarketplaceFetchPolicy.ShouldRetry(0, true, true));
    }

    [Fact]
    public void ResolveSource_prefers_network_then_cache()
    {
        Assert.Equal(MarketplaceFetchSource.Network, MarketplaceFetchPolicy.ResolveSource(true, true));
        Assert.Equal(MarketplaceFetchSource.Cache, MarketplaceFetchPolicy.ResolveSource(false, true));
        Assert.Null(MarketplaceFetchPolicy.ResolveSource(false, false));
    }

    [Fact]
    public void SelectUsablePayload_picks_first_page_with_plugins()
    {
        string good = JsonSerializer.Serialize("1b:{\"plugins\":[{\"Manifest\":{\"Id\":\"a\"}}]}");
        string html1 = $"<html>self.__next_f.push([1,{good}])</html>";
        string html2 = "<html>no payload</html>";

        string? payload = MarketplaceFetchPolicy.SelectUsablePayload([html2, html1]);

        Assert.NotNull(payload);
        Assert.Single(MarketplacePayloadParser.ParsePlugins(payload));
        Assert.Null(MarketplaceFetchPolicy.SelectUsablePayload([html2]));
    }
}
