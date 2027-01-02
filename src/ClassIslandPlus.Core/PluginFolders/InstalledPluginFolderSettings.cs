namespace ClassIslandPlus.Core.PluginFolders;

/// <summary>
/// 「已安装插件文件夹」设置。与 ClassIsland 运行时无关，便于单元测试和未来版本迁移。
/// </summary>
public sealed class InstalledPluginFolderSettings
{
    /// <summary>当前配置结构版本。</summary>
    public int SchemaVersion { get; set; } = 1;

    /// <summary>是否启用已安装插件文件夹增强。默认开启。</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>用户创建的文件夹（按显示顺序）。</summary>
    public List<InstalledPluginFolder> Folders { get; set; } = [];

    /// <summary>插件 ID → 文件夹 ID；不存在的条目表示未分类。</summary>
    public Dictionary<string, string> Assignments { get; set; } = new(StringComparer.Ordinal);
}
