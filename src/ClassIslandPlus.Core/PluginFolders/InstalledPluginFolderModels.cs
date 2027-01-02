namespace ClassIslandPlus.Core.PluginFolders;

/// <summary>用户创建的「已安装插件」文件夹。</summary>
/// <param name="Id">文件夹唯一 ID。</param>
/// <param name="Name">显示名称。</param>
public sealed record InstalledPluginFolder(string Id, string Name);

/// <summary>一个已安装插件的展示条目（纯数据，不依赖 ClassIsland 运行时）。</summary>
/// <param name="Id">插件 ID。</param>
/// <param name="Name">插件名称。</param>
/// <param name="Description">插件描述。</param>
public sealed record InstalledPluginEntry(string Id, string Name, string Description);

/// <summary>已安装插件的文件夹分组结果。</summary>
/// <param name="Key">分组键；未分类组使用 <see cref="InstalledPluginFolderOrganizer.UncategorizedKey"/>。</param>
/// <param name="Name">显示名称。</param>
/// <param name="IsCustom">是否是用户创建的文件夹。</param>
/// <param name="Plugins">分组内的插件。</param>
public sealed record InstalledPluginFolderGroup(
    string Key, string Name, bool IsCustom, IReadOnlyList<InstalledPluginEntry> Plugins);
