using ClassIslandPlus.Core.Marketplace;
using Xunit;

namespace ClassIslandPlus.Core.Tests;

public class DownloadSourcePolicyTests
{
    [Fact]
    public void BuildDirectCandidates_includes_original_and_github_mirrors()
    {
        IReadOnlyList<DownloadCandidate> candidates = DownloadSourcePolicy.BuildDirectCandidates(
            "https://github.com/owner/repo/releases/download/1.0.0/plugin.cipx");

        Assert.Equal(3, candidates.Count);
        Assert.Equal("GitHub 直链", candidates[0].Label);
        Assert.Equal("https://github.com/owner/repo/releases/download/1.0.0/plugin.cipx", candidates[0].Url);
        Assert.Contains(candidates, x => x.Url == "https://ghfast.top/https://github.com/owner/repo/releases/download/1.0.0/plugin.cipx");
        Assert.Contains(candidates, x => x.Url == "https://github.moeyy.xyz/https://github.com/owner/repo/releases/download/1.0.0/plugin.cipx");
    }

    [Fact]
    public void BuildDirectCandidates_keeps_non_github_url_only()
    {
        IReadOnlyList<DownloadCandidate> candidates =
            DownloadSourcePolicy.BuildDirectCandidates("https://example.com/plugin.cipx");

        DownloadCandidate only = Assert.Single(candidates);
        Assert.Equal("https://example.com/plugin.cipx", only.Url);
        Assert.Equal(DownloadSourceKind.Direct, only.Kind);
    }

    [Fact]
    public void BuildDirectCandidates_returns_empty_for_blank_url()
    {
        Assert.Empty(DownloadSourcePolicy.BuildDirectCandidates("  "));
    }

    [Fact]
    public void BuildDirectCandidates_deduplicates_mirrors()
    {
        DownloadMirror[] mirrors =
        [
            new("same", "https://mirror.example/https://github.com"),
            new("same2", "https://mirror.example/https://github.com")
        ];

        IReadOnlyList<DownloadCandidate> candidates = DownloadSourcePolicy.BuildDirectCandidates(
            "https://github.com/o/r/releases/download/1.0.0/p.cipx", mirrors);

        Assert.Equal(2, candidates.Count);
    }

    [Fact]
    public void BuildCandidates_puts_chunk_channel_first_then_mirrors()
    {
        IReadOnlyList<DownloadCandidate> candidates = DownloadSourcePolicy.BuildCandidates(
            "https://ccipx.minisvc.com",
            "/cipx-chunks/latest__some.plugin/manifest.json",
            "https://github.com/o/r/releases/download/1.0.0/p.cipx");

        Assert.Equal(DownloadSourceKind.ChunkChannel, candidates[0].Kind);
        Assert.Equal("https://ccipx.minisvc.com/cipx-chunks/latest__some.plugin/manifest.json", candidates[0].Url);
        Assert.Contains(candidates, x => x.Url.StartsWith("https://ghfast.top/", StringComparison.Ordinal));
    }

    [Fact]
    public void BuildCandidates_skips_chunk_channel_when_manifest_missing()
    {
        IReadOnlyList<DownloadCandidate> candidates = DownloadSourcePolicy.BuildCandidates(
            "https://ccipx.minisvc.com", null, "https://example.com/p.cipx");

        DownloadCandidate only = Assert.Single(candidates);
        Assert.Equal(DownloadSourceKind.Direct, only.Kind);
    }

    [Fact]
    public void Rank_orders_by_speed_and_drops_failed_or_empty_probes()
    {
        DownloadCandidate fast = new("fast", DownloadSourceKind.Direct, "https://fast.example/p.cipx");
        DownloadCandidate slow = new("slow", DownloadSourceKind.Direct, "https://slow.example/p.cipx");
        DownloadCandidate failed = new("failed", DownloadSourceKind.Direct, "https://failed.example/p.cipx");
        DownloadCandidate empty = new("empty", DownloadSourceKind.Direct, "https://empty.example/p.cipx");

        IReadOnlyList<DownloadProbeResult> ranked = DownloadSourcePolicy.Rank(
        [
            new DownloadProbeResult(slow, true, 64 * 1024, 4000),
            new DownloadProbeResult(fast, true, 64 * 1024, 200),
            new DownloadProbeResult(failed, false, 0, 100),
            new DownloadProbeResult(empty, true, 0, 50)
        ]);

        Assert.Equal(2, ranked.Count);
        Assert.Equal("fast", ranked[0].Candidate.Label);
        Assert.Equal("slow", ranked[1].Candidate.Label);
    }

    [Fact]
    public void SelectFastest_returns_null_when_all_failed()
    {
        DownloadCandidate candidate = new("only", DownloadSourceKind.Direct, "https://example.com/p.cipx");
        DownloadProbeResult[] results = [new DownloadProbeResult(candidate, false, 0, 100, "timeout")];

        Assert.Null(DownloadSourcePolicy.SelectFastest(results));
    }

    [Fact]
    public void OrderCandidates_puts_measured_sources_first_then_keeps_fallbacks()
    {
        DownloadCandidate measured = new("measured", DownloadSourceKind.Direct, "https://a.example/p.cipx");
        DownloadCandidate fallbackA = new("fallbackA", DownloadSourceKind.Direct, "https://b.example/p.cipx");
        DownloadCandidate fallbackB = new("fallbackB", DownloadSourceKind.Direct, "https://c.example/p.cipx");
        DownloadProbeResult[] results =
        [
            new DownloadProbeResult(measured, true, 64 * 1024, 100),
            new DownloadProbeResult(fallbackA, false, 0, 100, "timeout")
        ];

        IReadOnlyList<DownloadCandidate> ordered = DownloadSourcePolicy.OrderCandidates(
            [fallbackA, fallbackB, measured], results);

        Assert.Equal(["measured", "fallbackA", "fallbackB"], ordered.Select(x => x.Label));
    }

    [Fact]
    public void UserAgent_identifies_the_plugin()
    {
        Assert.Contains("IslandKit", MarketplaceFetchPolicy.UserAgent, StringComparison.Ordinal);
        Assert.Contains("github.com/owoflying/IslandKit", MarketplaceFetchPolicy.UserAgent, StringComparison.Ordinal);
    }
}
