namespace ClassIslandPlus.Core.Sidebar;

/// <summary>
/// 侧边栏隐藏策略。所有“可不可以隐藏”的判断集中在这里。
/// </summary>
public static class SidebarPolicy
{
    /// <summary>本插件侧边栏设置页的 ID。只有此页面永远不允许被隐藏或折叠。</summary>
    public const string OwnPageId = "classislandplus.sidebar";

    /// <summary>本插件组件库管理页的 ID。</summary>
    public const string ComponentLibraryPageId = "classislandplus.componentlibrary";

    /// <summary>本插件插件市场增强设置页的 ID。</summary>
    public const string MarketplacePageId = "classislandplus.marketplace";

    /// <summary>本插件已安装插件文件夹设置页的 ID。</summary>
    public const string PluginFoldersPageId = "classislandplus.pluginfolders";

    /// <summary>本插件增强页面所属的独立分组 ID。</summary>
    public const string PlusGroupId = "classislandplus.group";

    /// <summary>本插件增强页面所属分组的显示名称。</summary>
    public const string PlusGroupName = "IslandKit";

    /// <summary>
    /// 本插件注册的、归入【IslandKit】分组的增强页面。
    /// 它们与普通插件页面一样可以被隐藏或折叠。
    /// </summary>
    public static readonly string[] GroupedPageIds =
    [
        ComponentLibraryPageId,
        MarketplacePageId,
        PluginFoldersPageId
    ];

    /// <summary>判断某个页面是否是本插件的增强页面（归入独立分组）。</summary>
    public static bool IsGroupedPage(string pageId)
    {
        return !string.IsNullOrWhiteSpace(pageId) &&
               GroupedPageIds.Contains(pageId, StringComparer.Ordinal);
    }

    /// <summary>本插件管理页面归属的内置分组（ClassIsland【通用】分组）。</summary>
    public const string GeneralGroupId = "classisland.general";

    /// <summary>内置【通用】分组名称，用于注册表里缺失该分组时的兜底显示。</summary>
    public const string GeneralGroupName = "通用";

    /// <summary>
    /// 判断某个页面 ID 在给定保护集合下是否允许进入隐藏/折叠状态。
    /// </summary>
    public static bool CanHide(string pageId, IReadOnlySet<string> protectedIds)
    {
        if (string.IsNullOrWhiteSpace(pageId))
        {
            return false;
        }

        return !IsProtected(pageId, protectedIds);
    }

    /// <summary>受保护页面只允许正常显示，不允许隐藏或折叠。</summary>
    public static bool CanChangeState(string pageId, SidebarPageState state, IReadOnlySet<string> protectedIds)
    {
        return state == SidebarPageState.Shown || CanHide(pageId, protectedIds);
    }

    /// <summary>
    /// 只有管理入口受保护。其它页面由 <paramref name="protectedIds"/> 决定，
    /// 本插件的增强页面不在其中，因此可以被隐藏或折叠。
    /// </summary>
    public static bool IsProtected(string pageId, IReadOnlySet<string> protectedIds)
    {
        return string.Equals(pageId, OwnPageId, StringComparison.Ordinal) ||
               protectedIds.Contains(pageId);
    }
}
