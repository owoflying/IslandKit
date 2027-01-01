namespace ClassIslandPlus.Core.Components;

/// <summary>已安装插件的来源描述，用于把组件归到所属插件。</summary>
/// <param name="Id">插件 ID（manifest id）。</param>
/// <param name="Name">插件显示名称。</param>
/// <param name="FolderPath">插件所在目录的绝对路径。</param>
/// <param name="AssemblyFileName">入口程序集文件名（含扩展名）。</param>
public sealed record PluginSourceDescriptor(
    string Id,
    string Name,
    string FolderPath,
    string AssemblyFileName);

/// <summary>
/// 根据组件所在程序集判断它来自哪个插件（或 ClassIsland 内置）。
/// 纯函数，便于单元测试。
/// </summary>
public static class ComponentSourceResolver
{
    private const string BuiltInAssemblyName = "ClassIsland";

    public static ComponentEntry CreateEntry(
        string id,
        string name,
        string description,
        string? assemblyLocation,
        string? assemblyName,
        IEnumerable<PluginSourceDescriptor> plugins)
    {
        (string sourceId, string sourceName) = Resolve(assemblyLocation, assemblyName, plugins);
        return new ComponentEntry(
            id,
            name,
            description ?? "",
            sourceId,
            sourceName);
    }

    public static (string Id, string Name) Resolve(
        string? assemblyLocation,
        string? assemblyName,
        IEnumerable<PluginSourceDescriptor> plugins)
    {
        PluginSourceDescriptor[] descriptors = (plugins ?? []).ToArray();

        // 1. 程序集位于插件目录下：一定属于该插件。
        if (!string.IsNullOrWhiteSpace(assemblyLocation))
        {
            string location = NormalizePath(assemblyLocation);
            foreach (PluginSourceDescriptor plugin in descriptors
                         .Where(x => !string.IsNullOrWhiteSpace(x.FolderPath))
                         .OrderByDescending(x => NormalizePath(x.FolderPath).Length))
            {
                string folder = NormalizePath(plugin.FolderPath);
                if (!folder.EndsWith(Path.DirectorySeparatorChar))
                {
                    folder += Path.DirectorySeparatorChar;
                }

                if (location.StartsWith(folder, StringComparison.OrdinalIgnoreCase))
                {
                    return (plugin.Id, plugin.Name);
                }
            }
        }

        // 2. 没有可用的路径信息时，退回到比较入口程序集文件名。
        if (!string.IsNullOrWhiteSpace(assemblyName))
        {
            foreach (PluginSourceDescriptor plugin in descriptors)
            {
                string fileName = Path.GetFileNameWithoutExtension(plugin.AssemblyFileName ?? "");
                if (fileName.Length > 0 &&
                    string.Equals(fileName, assemblyName, StringComparison.OrdinalIgnoreCase))
                {
                    return (plugin.Id, plugin.Name);
                }
            }

            if (assemblyName.StartsWith(BuiltInAssemblyName, StringComparison.OrdinalIgnoreCase))
            {
                return (ComponentLibraryOrganizer.BuiltInSourceId,
                    ComponentLibraryOrganizer.BuiltInSourceName);
            }
        }

        return ("unknown", ComponentLibraryOrganizer.UnknownSourceName);
    }

    private static string NormalizePath(string path)
    {
        try
        {
            return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch
        {
            return path;
        }
    }
}
