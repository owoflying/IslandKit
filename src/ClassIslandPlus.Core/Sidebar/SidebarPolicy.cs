namespace ClassIslandPlus.Core.Sidebar;

/// <summary>
/// 侧边栏隐藏策略。所有“可不可以隐藏”的判断集中在这里。
/// </summary>
public static class SidebarPolicy
{
    /// <summary>本插件侧边栏设置页的 ID。此页面永远不允许被隐藏。</summary>
    public const string OwnPageId = "classislandplus.sidebar";

    /// <summary>
    /// 判断某个页面 ID 在给定保护集合下是否允许隐藏。
    /// </summary>
    public static bool CanHide(string pageId, IReadOnlySet<string> protectedIds)
    {
        if (string.IsNullOrWhiteSpace(pageId))
        {
            return false;
        }

        return !IsProtected(pageId, protectedIds);
    }

    public static bool IsProtected(string pageId, IReadOnlySet<string> protectedIds)
    {
        return string.Equals(pageId, OwnPageId, StringComparison.Ordinal) ||
               protectedIds.Contains(pageId);
    }
}
