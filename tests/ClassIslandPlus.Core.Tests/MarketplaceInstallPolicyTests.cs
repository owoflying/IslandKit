using ClassIslandPlus.Core.Marketplace;
using Xunit;

namespace ClassIslandPlus.Core.Tests;

public class MarketplaceInstallPolicyTests
{
    [Fact]
    public void Auto_mode_starts_with_website_install()
    {
        MarketplaceSettings settings = new() { InstallMode = MarketplaceInstallMode.Auto };

        Assert.Equal(MarketplaceInstallMode.Website, MarketplaceInstallPolicy.GetInitialMode(settings));
    }

    [Fact]
    public void Explicit_modes_are_respected()
    {
        Assert.Equal(MarketplaceInstallMode.Direct,
            MarketplaceInstallPolicy.GetInitialMode(new MarketplaceSettings { InstallMode = MarketplaceInstallMode.Direct }));
        Assert.Equal(MarketplaceInstallMode.Website,
            MarketplaceInstallPolicy.GetInitialMode(new MarketplaceSettings { InstallMode = MarketplaceInstallMode.Website }));
    }

    [Fact]
    public void Fallback_only_in_auto_mode_on_confirmed_source_failure()
    {
        MarketplaceSettings auto = new() { InstallMode = MarketplaceInstallMode.Auto };
        MarketplaceSettings website = new() { InstallMode = MarketplaceInstallMode.Website };
        MarketplaceSettings direct = new() { InstallMode = MarketplaceInstallMode.Direct };

        Assert.True(MarketplaceInstallPolicy.ShouldFallbackToDirect(auto, MarketplaceFailureKind.SourceOrBuiltInMarket));
        Assert.False(MarketplaceInstallPolicy.ShouldFallbackToDirect(auto, MarketplaceFailureKind.Other));
        Assert.False(MarketplaceInstallPolicy.ShouldFallbackToDirect(auto, MarketplaceFailureKind.None));
        Assert.False(MarketplaceInstallPolicy.ShouldFallbackToDirect(website, MarketplaceFailureKind.SourceOrBuiltInMarket));
        Assert.False(MarketplaceInstallPolicy.ShouldFallbackToDirect(direct, MarketplaceFailureKind.SourceOrBuiltInMarket));
    }

    [Theory]
    [InlineData("无法加载插件源：get.classisland.tech 返回 502")]
    [InlineData("无法下载插件源 https://get.classisland.tech/d/ClassIsland-Ningbo-S3/classisland/plugin/index.zip")]
    [InlineData("ClassIsland/PluginIndex/releases/download/latest/index.zip 404")]
    [InlineData("The archive entry was compressed using an unsupported compression method (index.v2.json)")]
    [InlineData("插件市场数据源不可用")]
    public void Classify_recognises_source_or_builtin_market_failures(string message)
    {
        Assert.Equal(MarketplaceFailureKind.SourceOrBuiltInMarket, MarketplaceInstallPolicy.Classify(message));
    }

    [Theory]
    [InlineData("连接超时")]
    [InlineData("用户取消")]
    [InlineData("无法解析插件 ID")]
    [InlineData("")]
    [InlineData(null)]
    public void Classify_does_not_fallback_for_other_reasons(string? message)
    {
        Assert.Equal(MarketplaceFailureKind.Other, MarketplaceInstallPolicy.Classify(message));
    }

    [Fact]
    public void Classify_gives_cancellation_precedence_over_source_markers()
    {
        Assert.Equal(MarketplaceFailureKind.Other,
            MarketplaceInstallPolicy.Classify("无法加载插件源：用户取消"));
    }

    [Fact]
    public void ClassifyFromException_walks_inner_exceptions()
    {
        Exception ex = new InvalidOperationException("outer",
            new IOException("无法加载插件源：get.classisland.tech 超时 502"));

        Assert.Equal(MarketplaceFailureKind.SourceOrBuiltInMarket,
            MarketplaceInstallPolicy.ClassifyFromException(ex));
        Assert.Equal(MarketplaceFailureKind.None,
            MarketplaceInstallPolicy.ClassifyFromException(null));
    }
}
