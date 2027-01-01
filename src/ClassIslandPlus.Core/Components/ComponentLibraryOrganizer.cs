namespace ClassIslandPlus.Core.Components;

/// <summary>组件来源，用于“按插件筛选”。</summary>
/// <param name="Id">来源 ID；内置组件为 <see cref="ComponentLibraryOrganizer.BuiltInSourceId"/>。</param>
/// <param name="Name">来源显示名称。</param>
/// <param name="Count">该来源下的组件数量。</param>
public sealed record ComponentSource(string Id, string Name, int Count);

/// <summary>
/// 组件库的分组与筛选逻辑。纯函数，便于单元测试。
/// </summary>
public static class ComponentLibraryOrganizer
{
    /// <summary>ClassIsland 内置组件的来源 ID。</summary>
    public const string BuiltInSourceId = "classisland.builtin";

    /// <summary>ClassIsland 内置来源的显示名称。</summary>
    public const string BuiltInSourceName = "ClassIsland 内置";

    /// <summary>无法确定来源时的显示名称。</summary>
    public const string UnknownSourceName = "未知来源";

    /// <summary>自动分组（按来源插件）的键前缀。</summary>
    public const string AutoGroupPrefix = "auto:";

    /// <summary>汇总出现的来源，供按插件筛选使用。内置来源排在最前，其余按名称排序。</summary>
    public static IReadOnlyList<ComponentSource> GetSources(IEnumerable<ComponentEntry> entries)
    {
        return entries
            .GroupBy(x => x.SourceId, StringComparer.Ordinal)
            .Select(g => new ComponentSource(g.Key, ResolveSourceName(g.First()), g.Count()))
            .OrderBy(x => string.Equals(x.Id, BuiltInSourceId, StringComparison.Ordinal) ? 0 : 1)
            .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>
    /// 生成组件库文件夹分组。
    /// 手动归类的组件进入自定义文件夹（按创建顺序），其余按来源插件自动分组；
    /// 搜索关键词与来源筛选同时生效，空分组不显示。
    /// </summary>
    /// <param name="entries">全部组件。</param>
    /// <param name="folders">用户创建的文件夹，按显示顺序排列。</param>
    /// <param name="folderAssignments">组件 ID → 自定义文件夹 ID。</param>
    /// <param name="keyword">搜索关键词，空字符串表示不过滤。</param>
    /// <param name="sourceId">来源插件 ID 过滤，null 表示不过滤。</param>
    public static IReadOnlyList<ComponentGroup> BuildGroups(
        IEnumerable<ComponentEntry> entries,
        IReadOnlyList<ComponentFolderDefinition> folders,
        IReadOnlyDictionary<string, string> folderAssignments,
        string? keyword,
        string? sourceId)
    {
        string search = (keyword ?? "").Trim();
        bool filtering = search.Length > 0 || !string.IsNullOrEmpty(sourceId);
        List<ComponentEntry> filtered = entries
            .Where(x => string.IsNullOrEmpty(sourceId) ||
                        string.Equals(x.SourceId, sourceId, StringComparison.Ordinal))
            .Where(x => search.Length == 0 || Matches(x, search))
            .ToList();

        List<ComponentGroup> groups = [];

        // 1. 自定义文件夹（按创建顺序）。手动指定的组件优先归入文件夹。
        //    没有筛选条件时，空的自定义文件夹也会显示，方便用户管理和往里归类组件。
        HashSet<string> validFolderIds = new(StringComparer.Ordinal);
        foreach (ComponentFolderDefinition folder in folders)
        {
            if (!validFolderIds.Add(folder.Id))
            {
                continue;
            }

            List<ComponentEntry> items = filtered
                .Where(x => folderAssignments.TryGetValue(x.Id, out string? assigned) &&
                            string.Equals(assigned, folder.Id, StringComparison.Ordinal))
                .ToList();
            if (items.Count > 0 || !filtering)
            {
                groups.Add(new ComponentGroup(folder.Id, folder.Name, true, items));
            }
        }

        // 2. 其余组件按来源插件自动分组。
        List<IGrouping<string, ComponentEntry>> autoGroups = filtered
            .Where(x => !folderAssignments.TryGetValue(x.Id, out string? assigned) ||
                        !validFolderIds.Contains(assigned))
            .GroupBy(x => x.SourceId, StringComparer.Ordinal)
            .OrderBy(g => string.Equals(g.Key, BuiltInSourceId, StringComparison.Ordinal) ? 0 : 1)
            .ThenBy(g => ResolveSourceName(g.First()), StringComparer.OrdinalIgnoreCase)
            .ToList();
        foreach (IGrouping<string, ComponentEntry> group in autoGroups)
        {
            groups.Add(new ComponentGroup(
                AutoGroupPrefix + group.Key,
                ResolveSourceName(group.First()),
                false,
                group.ToList()));
        }

        return groups;
    }

    private static string ResolveSourceName(ComponentEntry entry)
    {
        return string.IsNullOrWhiteSpace(entry.SourceName)
            ? UnknownSourceName
            : entry.SourceName;
    }

    private static bool Matches(ComponentEntry entry, string keyword)
    {
        return entry.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
               entry.Description.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
               entry.Id.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
               ResolveSourceName(entry).Contains(keyword, StringComparison.OrdinalIgnoreCase);
    }
}
