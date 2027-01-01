namespace ClassIslandPlus.Core.Sidebar;

/// <summary>
/// 持久化的侧边栏设置。字段只增不改，保证未来版本可以平滑升级。
/// </summary>
public sealed class SidebarSettings
{
    public const int CurrentSchemaVersion = 2;

    /// <summary>
    /// 设置格式版本，用于将来迁移旧配置。
    /// </summary>
    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    /// <summary>
    /// 被隐藏（不在侧边栏显示）的页面 ID 集合。
    /// </summary>
    public List<string> HiddenPageIds { get; set; } = [];

    /// <summary>
    /// 被折叠（归入“折叠”分组）的页面 ID 集合。
    /// 同一页面同时出现在两个集合时，以隐藏为准。
    /// </summary>
    public List<string> CollapsedPageIds { get; set; } = [];
}
