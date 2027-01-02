namespace ClassIslandPlus.Core.Components;

/// <summary>由用户创建的组件文件夹。</summary>
public sealed class ComponentFolderDefinition
{
    public string Id { get; set; } = "";

    public string Name { get; set; } = "";
}

/// <summary>
/// 持久化的组件库文件夹设置。字段只增不改，保证未来版本可以平滑升级。
/// </summary>
public sealed class ComponentLibrarySettings
{
    public const int CurrentSchemaVersion = 1;

    /// <summary>设置格式版本，用于将来迁移旧配置。</summary>
    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    /// <summary>是否启用组件库增强（搜索、来源筛选、文件夹归类与添加指示器）。默认开启。</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>用户创建的文件夹，按创建顺序排列。</summary>
    public List<ComponentFolderDefinition> Folders { get; set; } = [];

    /// <summary>组件 ID → 自定义文件夹 ID。没有记录时按来源插件自动归类。</summary>
    public Dictionary<string, string> Assignments { get; set; } = new(StringComparer.Ordinal);
}
