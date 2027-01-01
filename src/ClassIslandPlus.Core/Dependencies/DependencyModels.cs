namespace ClassIslandPlus.Core.Dependencies;

/// <summary>依赖图中一个插件节点（纯数据，不依赖 ClassIsland 运行时）。</summary>
public sealed record DependencyNode(
    string Id,
    string Name,
    string Version,
    bool IsRequired,
    int Depth,
    bool IsInstalled,
    bool IsResolvable,
    IReadOnlyList<DependencyEdge> Edges);

/// <summary>一条依赖关系：<paramref name="FromId"/> 依赖 <paramref name="ToId"/>。</summary>
public sealed record DependencyEdge(string FromId, string ToId, bool IsRequired);

/// <summary>依赖图中展示给用户的一行。</summary>
public sealed record DependencySelectionItem(
    string Id,
    string Name,
    string Version,
    bool IsRequired,
    int Depth,
    bool IsInstalled,
    bool IsResolvable,
    bool IsSelectedByDefault);

/// <summary>可查询的插件依赖信息（由插件层适配后传入）。</summary>
public sealed class DependencyCatalog
{
    private readonly Dictionary<string, DependencyCatalogEntry> _entries;

    public DependencyCatalog(IEnumerable<DependencyCatalogEntry> entries)
    {
        _entries = entries
            .Where(x => !string.IsNullOrWhiteSpace(x.Id))
            .GroupBy(x => x.Id, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        InstalledIds = new HashSet<string>(StringComparer.Ordinal);
        QueuedIds = new HashSet<string>(StringComparer.Ordinal);
    }

    /// <summary>已安装的插件 ID 集合。</summary>
    public HashSet<string> InstalledIds { get; }

    /// <summary>已在下载队列或已有安装包的插件 ID 集合（避免重复下载）。</summary>
    public HashSet<string> QueuedIds { get; }

    public bool TryGet(string id, out DependencyCatalogEntry entry) => _entries.TryGetValue(id, out entry!);

    public IReadOnlyCollection<string> Ids => _entries.Keys;
}

/// <summary>目录里的一个插件条目。</summary>
public sealed record DependencyCatalogEntry(
    string Id,
    string Name,
    string Version,
    IReadOnlyList<DependencyEdge> Dependencies);
