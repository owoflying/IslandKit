namespace ClassIslandPlus.Core.Marketplace;

/// <summary>下载源的种类。</summary>
public enum DownloadSourceKind
{
    /// <summary>网页市场（ccipx）的分块下载通道。</summary>
    ChunkChannel = 0,

    /// <summary>插件原始下载地址或 GitHub 镜像直链。</summary>
    Direct = 1
}

/// <summary>一个候选下载源。</summary>
public sealed record DownloadCandidate(string Label, DownloadSourceKind Kind, string Url);

/// <summary>一次测速的结果。</summary>
public sealed record DownloadProbeResult(
    DownloadCandidate Candidate,
    bool Succeeded,
    long Bytes,
    double ElapsedMilliseconds,
    string? Error = null)
{
    /// <summary>估算速率（字节/秒）；测量失败或耗时为 0 时返回 0。</summary>
    public double BytesPerSecond => ElapsedMilliseconds <= 0 ? 0 : Bytes * 1000.0 / ElapsedMilliseconds;
}

/// <summary>一个 GitHub 镜像（镜像根以 https://github.com 的替换前缀表示）。</summary>
public sealed record DownloadMirror(string Label, string Root);

/// <summary>
/// 多下载源策略：生成候选下载源、按测速结果选出最快且可用的源。
/// 这里只做纯逻辑，网络探测由插件层实现，方便单元测试。
/// </summary>
public static class DownloadSourcePolicy
{
    private const string GitHubRoot = "https://github.com";

    /// <summary>与 ClassIsland 官方索引一致的默认 GitHub 镜像。</summary>
    public static IReadOnlyList<DownloadMirror> DefaultMirrors { get; } =
    [
        new("ghfast.top 镜像", "https://ghfast.top/https://github.com"),
        new("moeyy 镜像", "https://github.moeyy.xyz/https://github.com")
    ];

    /// <summary>
    /// 根据原始下载地址生成直链候选：原始地址在前，随后是各 GitHub 镜像地址。
    /// 地址为空或不是 GitHub 地址时，只返回原始地址。
    /// </summary>
    public static IReadOnlyList<DownloadCandidate> BuildDirectCandidates(
        string downloadUrl,
        IEnumerable<DownloadMirror>? mirrors = null)
    {
        if (string.IsNullOrWhiteSpace(downloadUrl))
        {
            return [];
        }

        List<DownloadCandidate> candidates = [];
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);

        string original = downloadUrl.Trim();
        string label = original.StartsWith(GitHubRoot + "/", StringComparison.OrdinalIgnoreCase)
            ? "GitHub 直链"
            : "插件原始下载源";
        if (seen.Add(original))
        {
            candidates.Add(new DownloadCandidate(label, DownloadSourceKind.Direct, original));
        }

        if (!original.StartsWith(GitHubRoot + "/", StringComparison.OrdinalIgnoreCase))
        {
            return candidates;
        }

        string suffix = original[GitHubRoot.Length..];
        foreach (DownloadMirror mirror in mirrors ?? DefaultMirrors)
        {
            if (string.IsNullOrWhiteSpace(mirror.Root))
            {
                continue;
            }

            string url = mirror.Root.TrimEnd('/') + suffix;
            if (seen.Add(url))
            {
                candidates.Add(new DownloadCandidate(mirror.Label, DownloadSourceKind.Direct, url));
            }
        }

        return candidates;
    }

    /// <summary>
    /// 生成一个插件的全部候选下载源：网页市场分块通道（若有）加上原始直链与各 GitHub 镜像。
    /// </summary>
    /// <param name="siteRoot">网页市场根地址。</param>
    /// <param name="chunkManifestPath">分块清单路径（绝对或相对）；为空表示没有分块通道。</param>
    /// <param name="downloadUrl">插件原始下载地址；可为空。</param>
    /// <param name="mirrors">GitHub 镜像列表；为空时使用默认镜像。</param>
    public static IReadOnlyList<DownloadCandidate> BuildCandidates(
        string siteRoot,
        string? chunkManifestPath,
        string? downloadUrl,
        IEnumerable<DownloadMirror>? mirrors = null)
    {
        List<DownloadCandidate> candidates = [];
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(chunkManifestPath))
        {
            string manifestUrl = chunkManifestPath.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                ? chunkManifestPath
                : siteRoot.TrimEnd('/') + "/" + chunkManifestPath.TrimStart('/');
            string label = chunkManifestPath.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                ? "网页市场分块通道"
                : "ccipx 网页市场分块通道";
            if (seen.Add(manifestUrl))
            {
                candidates.Add(new DownloadCandidate(label, DownloadSourceKind.ChunkChannel, manifestUrl));
            }
        }

        foreach (DownloadCandidate direct in BuildDirectCandidates(downloadUrl ?? "", mirrors))
        {
            if (seen.Add(direct.Url))
            {
                candidates.Add(direct);
            }
        }

        return candidates;
    }

    /// <summary>
    /// 根据测速结果排序候选源：仅保留成功且确实传输了数据的源，
    /// 按估算速率从快到慢排列，同速率按耗时从短到长。
    /// </summary>
    public static IReadOnlyList<DownloadProbeResult> Rank(IEnumerable<DownloadProbeResult> results)
    {
        return results
            .Where(x => x.Succeeded && x.Bytes > 0)
            .OrderByDescending(x => x.BytesPerSecond)
            .ThenBy(x => x.ElapsedMilliseconds)
            .ToList();
    }

    /// <summary>
    /// 从测速结果中选出最快的可用下载源；全部失败时返回 null。
    /// </summary>
    public static DownloadCandidate? SelectFastest(IEnumerable<DownloadProbeResult> results)
    {
        return Rank(results).FirstOrDefault()?.Candidate;
    }

    /// <summary>
    /// 排定实际尝试顺序：测速成功的候选按速度从快到慢排在前面，
    /// 其余候选按原顺序排在后面作为回退，避免某个源失败后无源可用。
    /// </summary>
    public static IReadOnlyList<DownloadCandidate> OrderCandidates(
        IReadOnlyList<DownloadCandidate> candidates,
        IEnumerable<DownloadProbeResult> results)
    {
        List<DownloadCandidate> ordered = [];
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        foreach (DownloadProbeResult result in Rank(results))
        {
            if (seen.Add(result.Candidate.Url))
            {
                ordered.Add(result.Candidate);
            }
        }

        foreach (DownloadCandidate candidate in candidates)
        {
            if (seen.Add(candidate.Url))
            {
                ordered.Add(candidate);
            }
        }

        return ordered;
    }
}
