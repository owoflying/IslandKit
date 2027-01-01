using System.Text.Json.Serialization;

namespace ClassIslandPlus.Core.Sidebar;

/// <summary>
/// 持久化的侧边栏设置。字段只增不改，保证未来版本可以平滑升级。
/// </summary>
public sealed class SidebarSettings
{
    public const int CurrentSchemaVersion = 1;

    /// <summary>
    /// 设置格式版本，用于将来迁移旧配置。
    /// </summary>
    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    /// <summary>
    /// 被隐藏的侧边栏页面 ID 集合。
    /// </summary>
    public List<string> HiddenPageIds { get; set; } = [];
}
