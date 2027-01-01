using System.Reflection;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Models.Plugin;
using ClassIsland.Core.Services.Registry;
using ClassIsland.Shared;
using ClassIslandPlus.Core.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ClassIslandPlus.ComponentLibrary;

/// <summary>
/// 组件库增强服务：负责把 ClassIsland 的组件注册表转换成可分类的组件条目，
/// 并提供组件库文件夹设置的持久化。
/// </summary>
public sealed class ComponentLibraryService
{
    private const string LogPrefix = "[ClassIsland+] ";

    private static ILogger? _logger;

    private readonly ComponentLibrarySettingsStore _store;

    public ComponentLibraryService(string configDirectory)
    {
        _store = new ComponentLibrarySettingsStore(Path.Combine(configDirectory, "ComponentLibrary.json"));
        _store.Load();

        try
        {
            _logger = IAppHost.Host?.Services.GetService<ILoggerFactory>()?.CreateLogger("ClassIslandPlus");
        }
        catch
        {
            // 日志服务不可用时仍然可以工作。
        }

        if (_store.LastError != null)
        {
            Log(_store.LastError);
        }
    }

    public ComponentLibrarySettingsStore Store => _store;

    /// <summary>获取全部已注册组件，并解析其来源插件。</summary>
    public IReadOnlyList<ComponentEntry> GetEntries()
    {
        List<ComponentEntry> entries = [];
        try
        {
            PluginSourceDescriptor[] plugins = GetPluginDescriptors();
            foreach (ComponentInfo info in ComponentRegistryService.Registered.ToArray())
            {
                if (ReferenceEquals(info, ComponentInfo.Empty))
                {
                    continue;
                }

                Type? componentType = info.ComponentType;
                Assembly? assembly = componentType?.Assembly;
                string? location = null;
                string? assemblyName = null;
                try
                {
                    location = assembly?.Location;
                    assemblyName = assembly?.GetName().Name;
                }
                catch
                {
                    // 动态程序集可能没有位置信息，后面会回退到未知来源。
                }

                entries.Add(ComponentSourceResolver.CreateEntry(
                    info.Guid.ToString(),
                    info.Name,
                    info.Description,
                    location,
                    assemblyName,
                    plugins));
            }
        }
        catch (Exception ex)
        {
            Log($"读取组件注册表失败：{ex.Message}");
        }

        return entries;
    }

    /// <summary>按组件 GUID 查找注册信息，用于图标和拖拽。</summary>
    public ComponentInfo? FindComponentInfo(string id)
    {
        try
        {
            return ComponentRegistryService.Registered.FirstOrDefault(x =>
                string.Equals(x.Guid.ToString(), id, StringComparison.OrdinalIgnoreCase));
        }
        catch
        {
            return null;
        }
    }

    private static PluginSourceDescriptor[] GetPluginDescriptors()
    {
        try
        {
            IReadOnlyList<PluginInfo> plugins = IPluginService.LoadedPlugins;
            return plugins
                .Where(x => x.Manifest != null && !string.IsNullOrWhiteSpace(x.Manifest.Id))
                .Select(x => new PluginSourceDescriptor(
                    x.Manifest.Id,
                    string.IsNullOrWhiteSpace(x.Manifest.Name) ? x.Manifest.Id : x.Manifest.Name,
                    x.PluginFolderPath ?? "",
                    x.Manifest.EntranceAssembly ?? ""))
                .ToArray();
        }
        catch (Exception ex)
        {
            Log($"读取插件列表失败：{ex.Message}");
            return [];
        }
    }

    private static void Log(string message)
    {
        Console.WriteLine(LogPrefix + message);
        try
        {
            _logger?.LogInformation("{Message}", LogPrefix + message);
        }
        catch
        {
            // 日志输出失败不能影响主流程。
        }
    }
}
