namespace ClassIslandPlus.Core.PluginFolders;

/// <summary>
/// 已安装插件的文件夹分组逻辑：手动归类的插件进入自定义文件夹，其余进入「未分类」；
/// 支持关键词搜索与按文件夹筛选。纯函数，便于单元测试。
/// </summary>
public static class InstalledPluginFolderOrganizer
{
    /// <summary>「未分类」分组的键。</summary>
    public const string UncategorizedKey = "__uncategorized__";

    /// <summary>「未分类」分组的显示名称。</summary>
    public const string UncategorizedName = "未分类";

    /// <summary>
    /// 生成文件夹分组。自定义文件夹按创建顺序排在前面，未分类排在最后；
    /// 没有筛选条件时空的自定义文件夹仍显示，便于管理与拖入归类。
    /// </summary>
    /// <param name="plugins">全部已安装插件。</param>
    /// <param name="folders">用户创建的文件夹，按显示顺序排列。</param>
    /// <param name="assignments">插件 ID → 文件夹 ID。</param>
    /// <param name="keyword">搜索关键词，空字符串表示不过滤。</param>
    /// <param name="folderFilter">只显示该文件夹；null 或空表示全部；<see cref="UncategorizedKey"/> 表示只看未分类。</param>
    public static IReadOnlyList<InstalledPluginFolderGroup> BuildGroups(
        IEnumerable<InstalledPluginEntry> plugins,
        IReadOnlyList<InstalledPluginFolder> folders,
        IReadOnlyDictionary<string, string> assignments,
        string? keyword,
        string? folderFilter)
    {
        string search = (keyword ?? "").Trim();
        bool filtering = search.Length > 0;
        HashSet<string> validFolderIds = new(StringComparer.Ordinal);
        foreach (InstalledPluginFolder folder in folders)
        {
            validFolderIds.Add(folder.Id);
        }

        List<InstalledPluginEntry> filtered = plugins
            .Where(x => search.Length == 0 || Matches(x, search))
            .ToList();

        string? ResolveFolder(string pluginId)
        {
            return assignments.TryGetValue(pluginId, out string? id) && validFolderIds.Contains(id)
                ? id
                : null;
        }

        List<InstalledPluginFolderGroup> groups = [];
        foreach (InstalledPluginFolder folder in folders)
        {
            // 指定「只看未分类」时不显示任何自定义文件夹；指定具体文件夹时只显示该文件夹。
            if (!string.IsNullOrEmpty(folderFilter) &&
                !string.Equals(folderFilter, folder.Id, StringComparison.Ordinal))
            {
                continue;
            }

            List<InstalledPluginEntry> items = filtered
                .Where(x => string.Equals(ResolveFolder(x.Id), folder.Id, StringComparison.Ordinal))
                .ToList();
            if (items.Count > 0 || (!filtering && string.IsNullOrEmpty(folderFilter)) ||
                string.Equals(folderFilter, folder.Id, StringComparison.Ordinal))
            {
                groups.Add(new InstalledPluginFolderGroup(folder.Id, folder.Name, true, items));
            }
        }

        bool showUncategorized = string.IsNullOrEmpty(folderFilter) ||
                                string.Equals(folderFilter, UncategorizedKey, StringComparison.Ordinal);
        if (showUncategorized)
        {
            List<InstalledPluginEntry> uncategorized = filtered
                .Where(x => ResolveFolder(x.Id) == null)
                .ToList();
            // 指定了具体文件夹时，只显示该文件夹；未分类只在「全部」或「只看未分类」时出现。
            bool onlySpecificFolder = !string.IsNullOrEmpty(folderFilter) &&
                                     !string.Equals(folderFilter, UncategorizedKey, StringComparison.Ordinal);
            if ((uncategorized.Count > 0 || !filtering) && !onlySpecificFolder)
            {
                groups.Add(new InstalledPluginFolderGroup(
                    UncategorizedKey, UncategorizedName, false, uncategorized));
            }
        }

        return groups;
    }

    /// <summary>按文件夹筛选后需要显示的插件 ID 集合（用于过滤原生插件列表）。</summary>
    public static IReadOnlySet<string> FilterPluginIds(
        IEnumerable<InstalledPluginEntry> plugins,
        IReadOnlyList<InstalledPluginFolder> folders,
        IReadOnlyDictionary<string, string> assignments,
        string? keyword,
        string? folderFilter)
    {
        string search = (keyword ?? "").Trim();
        HashSet<string> validFolderIds = folders.Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
        return plugins
            .Where(x => search.Length == 0 || Matches(x, search))
            .Where(x =>
            {
                string? assigned = assignments.TryGetValue(x.Id, out string? id) && validFolderIds.Contains(id)
                    ? id
                    : null;
                if (string.IsNullOrEmpty(folderFilter))
                {
                    return true;
                }

                return string.Equals(folderFilter, UncategorizedKey, StringComparison.Ordinal)
                    ? assigned == null
                    : string.Equals(assigned, folderFilter, StringComparison.Ordinal);
            })
            .Select(x => x.Id)
            .ToHashSet(StringComparer.Ordinal);
    }

    private static bool Matches(InstalledPluginEntry plugin, string keyword)
    {
        return plugin.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
               plugin.Description.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
               plugin.Id.Contains(keyword, StringComparison.OrdinalIgnoreCase);
    }
}
