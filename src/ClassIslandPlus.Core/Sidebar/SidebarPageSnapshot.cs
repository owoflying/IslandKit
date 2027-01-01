namespace ClassIslandPlus.Core.Sidebar;

/// <summary>
/// 从 ClassIsland 设置页面注册信息中读取到的一条侧边栏页面快照。
/// </summary>
/// <param name="Id">页面 ID。</param>
/// <param name="Name">页面显示名称。</param>
/// <param name="Category">设置页面分类枚举值。</param>
/// <param name="GroupId">所属分组 ID，可能为 null。</param>
/// <param name="HideDefault">注册时是否默认隐藏。</param>
public sealed record SidebarPageSnapshot(
    string Id,
    string Name,
    int Category,
    string? GroupId,
    bool HideDefault);
