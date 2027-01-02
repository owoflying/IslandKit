using System.IO;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Models.Plugin;
using ClassIslandPlus.Core.PluginFolders;

namespace ClassIslandPlus.PluginFolders;

/// <summary>
/// 已安装插件文件夹服务：读取 ClassIsland 已加载的插件列表，结合用户自定义的文件夹进行分组，
/// 并提供文件夹的增删改与归类操作。只依赖公开的插件 SDK 接口。
/// </summary>
public sealed class InstalledPluginFolderService
{
    private readonly InstalledPluginFolderSettingsStore _store;

    public InstalledPluginFolderService(string configDirectory)
    {
        _store = new InstalledPluginFolderSettingsStore(
            Path.Combine(configDirectory, "PluginFolders.json"));
    }

    public InstalledPluginFolderSettingsStore Store => _store;

    /// <summary>读取当前已安装的插件（纯数据条目）。</summary>
    public IReadOnlyList<InstalledPluginEntry> GetInstalledPlugins()
    {
        List<InstalledPluginEntry> entries = [];
        try
        {
            foreach (PluginInfo plugin in IPluginService.LoadedPlugins)
            {
                PluginManifest? manifest = plugin.Manifest;
                if (manifest == null || string.IsNullOrWhiteSpace(manifest.Id))
                {
                    continue;
                }

                entries.Add(new InstalledPluginEntry(
                    manifest.Id,
                    string.IsNullOrWhiteSpace(manifest.Name) ? manifest.Id : manifest.Name,
                    manifest.Description ?? ""));
            }
        }
        catch
        {
            // 插件列表不可用时返回空列表。
        }

        return entries;
    }

    public IReadOnlyList<InstalledPluginFolderGroup> BuildGroups(string? keyword, string? folderFilter)
    {
        return InstalledPluginFolderOrganizer.BuildGroups(
            GetInstalledPlugins(), _store.Folders, _store.Assignments, keyword, folderFilter);
    }

    public IReadOnlySet<string> FilterPluginIds(string? keyword, string? folderFilter)
    {
        return InstalledPluginFolderOrganizer.FilterPluginIds(
            GetInstalledPlugins(), _store.Folders, _store.Assignments, keyword, folderFilter);
    }
}
