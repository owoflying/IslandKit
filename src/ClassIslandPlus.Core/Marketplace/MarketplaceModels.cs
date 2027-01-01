namespace ClassIslandPlus.Core.Marketplace;

/// <summary>从网页插件市场解析出的一个插件条目。</summary>
public sealed record MarketplacePlugin(
    string Id,
    string Name,
    string Description,
    string Version,
    string ApiVersion,
    string Author,
    string ProjectUrl,
    string ReadmeUrl,
    string IconUrl,
    string DownloadUrl,
    string DownloadMd5,
    string ChunkManifestPath,
    string LocalReadmePath,
    long DownloadCount,
    long StarsCount,
    string DependenciesJson,
    string CachedIconFile,
    string CachedIconFileMin);

/// <summary>插件分块下载清单（与 ccipx 网站的 manifest.json 结构一致）。</summary>
public sealed record MarketplaceChunkManifest(
    string FileName,
    long TotalSize,
    int ChunkSize,
    IReadOnlyList<string> Chunks,
    string? Md5,
    IReadOnlyList<string>? ChunkMd5s);

/// <summary>一次下载/安装尝试的结果分类，用于决定是否回退。</summary>
public enum MarketplaceFailureKind
{
    /// <summary>没有失败。</summary>
    None = 0,

    /// <summary>网站自带的 ClassIsland 安装方式失败，且符合「下载源或自带插件市场问题」的特征。</summary>
    SourceOrBuiltInMarket = 1,

    /// <summary>其它原因（网络、取消、用户拒绝等），不应自动回退到直接安装。</summary>
    Other = 2
}
