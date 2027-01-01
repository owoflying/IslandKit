namespace ClassIslandPlus.Core.Sidebar;

/// <summary>
/// 侧边栏隐藏策略。所有“可不可以隐藏”的判断集中在这里。
/// </summary>
public static class SidebarPolicy
{
    /// <summary>本插件侧边栏设置页的 ID。此页面永远不允许被隐藏。</summary>
    public const string OwnPageId = "classislandplus.sidebar";

    /// <summary>本插件组件库管理页的 ID。</summary>
    public const string ComponentLibraryPageId = "classislandplus.componentlibrary";

    /// <summary>本插件插件市场增强设置页的 ID。</summary>
    public const string MarketplacePageId = "classislandplus.marketplace";

    /// <summary>
    /// 本插件注册的所有管理页面。它们都允许在侧边栏中被管理，但永远不能被隐藏或折叠，
    /// 以免用户失去重新打开管理功能的入口。
    /// </summary>
    public static readonly string[] ManagedPageIds =
    [
        OwnPageId,
        ComponentLibraryPageId,
        MarketplacePageId
    ];

    /// <summary>判断某个页面是否为本插件自己的管理页面。</summary>
    public static bool IsManagedPage(string pageId)
    {
        return !string.IsNullOrWhiteSpace(pageId) &&
               ManagedPageIds.Contains(pageId, StringComparer.Ordinal);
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

    public static bool IsProtected(string pageId, IReadOnlySet<string> protectedIds)
    {
        return IsManagedPage(pageId) ||
               protectedIds.Contains(pageId);
    }
}
