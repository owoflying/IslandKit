namespace ClassIslandPlus.Core.Sidebar;

/// <summary>侧边栏条目在设置窗口中的显示状态。</summary>
public enum SidebarPageState
{
    /// <summary>在侧边栏正常显示。</summary>
    Shown = 0,

    /// <summary>不从侧边栏显示，但仍可从管理页临时打开。</summary>
    Hidden = 1,

    /// <summary>在侧边栏中归入“折叠”分组显示。</summary>
    Collapsed = 2
}
