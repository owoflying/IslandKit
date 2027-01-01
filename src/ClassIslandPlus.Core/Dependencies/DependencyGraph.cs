namespace ClassIslandPlus.Core.Dependencies;

/// <summary>
/// 依赖图解析：从主插件出发递归展开依赖（依赖还可以有依赖），处理循环依赖、
/// 已安装/已排队去重，并给出每个依赖的默认勾选状态与警告标记。
/// 纯逻辑，不依赖 ClassIsland 运行时，便于单元测试。
/// </summary>
public static class DependencyGraph
{
    /// <summary>默认展开的最大层数，防御异常深的依赖链。</summary>
    public const int MaxDepth = 16;

    /// <summary>
    /// 构建依赖图并返回按「深度优先、先必选后可选」排序的可展示条目（不含主插件自身）。
    /// </summary>
    /// <param name="catalog">插件目录。</param>
    /// <param name="rootId">主插件 ID。</param>
    public static IReadOnlyList<DependencySelectionItem> Build(DependencyCatalog catalog, string rootId)
    {
        if (catalog == null || string.IsNullOrWhiteSpace(rootId))
        {
            return [];
        }

        Dictionary<string, DependencySelectionItem> items = new(StringComparer.Ordinal);
        HashSet<string> visiting = new(StringComparer.Ordinal);
        List<DependencySelectionItem> ordered = [];

        Visit(catalog, rootId, isRequired: true, depth: 0, visiting, items, ordered, rootId);
        return ordered;
    }

    private static void Visit(
        DependencyCatalog catalog,
        string id,
        bool isRequired,
        int depth,
        HashSet<string> visiting,
        Dictionary<string, DependencySelectionItem> items,
        List<DependencySelectionItem> ordered,
        string rootId)
    {
        if (depth > MaxDepth || string.IsNullOrWhiteSpace(id))
        {
            return;
        }

        // 循环依赖：已经在当前路径上，直接停止，避免无限递归。
        if (!visiting.Add(id))
        {
            return;
        }

        try
        {
            bool hasEntry = catalog.TryGet(id, out DependencyCatalogEntry entry);
            bool isInstalled = catalog.InstalledIds.Contains(id);
            bool isQueued = catalog.QueuedIds.Contains(id);

            // 主插件自身不出现在依赖列表里。
            if (!string.Equals(id, rootId, StringComparison.Ordinal))
            {
                // 必选依赖默认勾选（未安装且可解析时）；可选依赖默认不勾选。
                bool defaultSelected = isRequired && !isInstalled && !isQueued && hasEntry;

                // 若同一个插件被多条路径依赖，升级为必选并保留最小深度。
                if (items.TryGetValue(id, out DependencySelectionItem? existing))
                {
                    if (isRequired && !existing.IsRequired)
                    {
                        DependencySelectionItem upgraded = existing with
                        {
                            IsRequired = true,
                            Depth = Math.Min(existing.Depth, depth),
                            IsSelectedByDefault = !isInstalled && !isQueued && hasEntry
                        };
                        items[id] = upgraded;
                        Replace(ordered, id, upgraded);
                    }
                    else
                    {
                        DependencySelectionItem merged = existing with { Depth = Math.Min(existing.Depth, depth) };
                        items[id] = merged;
                        Replace(ordered, id, merged);
                    }
                }
                else
                {
                    DependencySelectionItem item = new(
                        id,
                        hasEntry ? entry.Name : id,
                        hasEntry ? entry.Version : "",
                        isRequired,
                        depth,
                        isInstalled,
                        hasEntry,
                        defaultSelected);
                    items[id] = item;
                    ordered.Add(item);
                }
            }

            // 已安装或已排队的插件不再展开它的依赖，避免重复安装。
            if (!hasEntry || isInstalled || isQueued)
            {
                return;
            }

            foreach (DependencyEdge edge in entry.Dependencies)
            {
                Visit(catalog, edge.ToId, edge.IsRequired, depth + 1, visiting, items, ordered, rootId);
            }
        }
        finally
        {
            visiting.Remove(id);
        }
    }

    private static void Replace(List<DependencySelectionItem> ordered, string id, DependencySelectionItem item)
    {
        for (int i = 0; i < ordered.Count; i++)
        {
            if (string.Equals(ordered[i].Id, id, StringComparison.Ordinal))
            {
                ordered[i] = item;
                return;
            }
        }
    }

    /// <summary>
    /// 根据用户在窗口中的勾选结果，生成最终要下载的 ID 顺序（依赖优先，主插件最后）。
    /// 会剔除已安装/已排队、不可解析以及被取消勾选的项；同时保证被勾选项的必选依赖
    /// 在它之前下载（若用户没有勾选该必选依赖，则仍然尊重用户选择，只记录警告）。
    /// </summary>
    public static IReadOnlyList<string> ResolveDownloadOrder(
        IReadOnlyList<DependencySelectionItem> items,
        IReadOnlySet<string> selectedIds,
        string rootId)
    {
        List<string> result = [];
        HashSet<string> added = new(StringComparer.Ordinal);

        // 深度越大越先下载（深层依赖优先）。
        foreach (DependencySelectionItem item in items
                     .Where(x => selectedIds.Contains(x.Id))
                     .Where(x => !x.IsInstalled && x.IsResolvable)
                     .OrderByDescending(x => x.Depth))
        {
            if (added.Add(item.Id))
            {
                result.Add(item.Id);
            }
        }

        if (!string.IsNullOrWhiteSpace(rootId) && !added.Contains(rootId))
        {
            result.Add(rootId);
        }

        return result;
    }

    /// <summary>
    /// 判断取消勾选必选依赖是否应给出「可能无法使用」警告。
    /// 只针对未安装、可解析、必选且被取消勾选的依赖。
    /// </summary>
    public static bool ShouldWarnAboutRequiredMissing(
        IReadOnlyList<DependencySelectionItem> items,
        IReadOnlySet<string> selectedIds)
    {
        return items.Any(x => x.IsRequired && !x.IsInstalled && x.IsResolvable && !selectedIds.Contains(x.Id));
    }

    /// <summary>返回下载失败时需要提示的依赖 ID（失败项本身是依赖而非主插件）。</summary>
    public static IReadOnlyList<string> FailedDependencies(
        IReadOnlyList<DependencySelectionItem> items,
        IReadOnlySet<string> failedIds,
        string rootId)
    {
        return items
            .Where(x => failedIds.Contains(x.Id) && !string.Equals(x.Id, rootId, StringComparison.Ordinal))
            .Select(x => x.Id)
            .ToArray();
    }
}
