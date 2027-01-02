using System.ComponentModel;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using ClassIslandPlus.Core.PluginFolders;
using FluentAvalonia.UI.Controls;

namespace ClassIslandPlus.PluginFolders;

/// <summary>文件夹图标方块的数据。</summary>
public sealed record PluginFolderRow(string Id, string Name, string CountText, bool IsCustom);

/// <summary>插件图标方块的数据。</summary>
public sealed record PluginTileRow(string Id, string Name, string Description, string FolderName);

/// <summary>已安装插件文件夹视图的视图模型。</summary>
public sealed class InstalledPluginFoldersViewModel : INotifyPropertyChanged
{
    private readonly InstalledPluginFolderService _service;
    private string _keyword = "";
    private string _statusMessage = "";

    public InstalledPluginFoldersViewModel(InstalledPluginFolderService service)
    {
        _service = service;
        _service.Store.Changed += (_, _) => Refresh();
        Refresh();
    }

    public InstalledPluginFolderService Service => _service;

    public IReadOnlyList<PluginFolderRow> Folders { get; private set; } = [];

    public IReadOnlyList<PluginTileRow> AllPlugins { get; private set; } = [];

    public string StatusMessage
    {
        get => _statusMessage;
        set
        {
            if (_statusMessage == value) { return; }
            _statusMessage = value;
            OnPropertyChanged();
        }
    }

    public string EmptyText => _service.GetInstalledPlugins().Count == 0
        ? "当前没有已安装的插件。"
        : "没有匹配的文件夹或插件。";

    public bool IsEmpty => Folders.Count == 0;

    public string HintText => "点击文件夹查看其中的插件；右键插件可把它归类到任意文件夹或改为未分类。";

    public void Refresh()
    {
        IReadOnlyList<InstalledPluginFolder> folders = _service.Store.Folders;
        IReadOnlyDictionary<string, string> assignments = _service.Store.Assignments;
        IReadOnlyList<InstalledPluginEntry> plugins = _service.GetInstalledPlugins();
        string keyword = _keyword.Trim();

        Folders = BuildFolderRows(folders, assignments, plugins, keyword);
        AllPlugins = plugins
            .Where(x => keyword.Length == 0 || Matches(x, keyword))
            .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .Select(x => new PluginTileRow(
                x.Id, x.Name, x.Description,
                ResolveFolderName(x.Id, folders, assignments)))
            .ToList();

        OnPropertyChanged(nameof(Folders));
        OnPropertyChanged(nameof(AllPlugins));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(EmptyText));
    }

    public void SetKeyword(string keyword)
    {
        _keyword = keyword ?? "";
        Refresh();
    }

    public void CreateFolder(string name)
    {
        string id = _service.Store.AddFolder(name);
        StatusMessage = string.IsNullOrEmpty(id)
            ? "请输入文件夹名称。"
            : $"已创建文件夹「{name}」。";
        Refresh();
    }

    public void RenameFolder(string id, string name)
    {
        _service.Store.RenameFolder(id, name);
        StatusMessage = $"已重命名为「{name}」。";
        Refresh();
    }

    public void DeleteFolder(string id)
    {
        _service.Store.RemoveFolder(id);
        StatusMessage = "文件夹已删除，其中的插件恢复为未分类。";
        Refresh();
    }

    public void Assign(string pluginId, string folderId)
    {
        _service.Store.Assign(pluginId, folderId);
        StatusMessage = string.IsNullOrEmpty(folderId)
            ? "已恢复为未分类。"
            : "已归类到所选文件夹。";
        Refresh();
    }

    public IReadOnlyList<InstalledPluginFolder> GetFolders() => _service.Store.Folders;

    public IReadOnlyList<PluginTileRow> PluginsInFolder(string? folderId)
    {
        IReadOnlyList<InstalledPluginFolder> folders = _service.Store.Folders;
        IReadOnlyDictionary<string, string> assignments = _service.Store.Assignments;
        string key = folderId ?? "";
        HashSet<string> valid = folders.Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
        return AllPlugins.Where(x =>
        {
            string assigned = assignments.TryGetValue(x.Id, out string? id) && valid.Contains(id) ? id : "";
            return string.Equals(assigned, key, StringComparison.Ordinal);
        }).ToList();
    }

    private static List<PluginFolderRow> BuildFolderRows(
        IReadOnlyList<InstalledPluginFolder> folders,
        IReadOnlyDictionary<string, string> assignments,
        IReadOnlyList<InstalledPluginEntry> plugins,
        string keyword)
    {
        List<PluginFolderRow> rows = [];
        HashSet<string> valid = folders.Select(x => x.Id).ToHashSet(StringComparer.Ordinal);

        // 自定义文件夹（显示插件数量）
        foreach (InstalledPluginFolder folder in folders)
        {
            int count = assignments.Count(x => string.Equals(x.Value, folder.Id, StringComparison.Ordinal));
            rows.Add(new PluginFolderRow(folder.Id, folder.Name, $"{count} 个插件", true));
        }

        // 未分类（固定在最后）
        int uncategorized = plugins.Count(x =>
            !assignments.TryGetValue(x.Id, out string? id) || !valid.Contains(id));
        rows.Add(new PluginFolderRow(
            InstalledPluginFolderOrganizer.UncategorizedKey,
            InstalledPluginFolderOrganizer.UncategorizedName,
            $"{uncategorized} 个插件", false));

        if (keyword.Length == 0)
        {
            return rows;
        }

        // 搜索时只保留含匹配插件的文件夹（未分类同理）。
        return rows.Where(row =>
        {
            string key = string.Equals(row.Id, InstalledPluginFolderOrganizer.UncategorizedKey,
                StringComparison.Ordinal) ? "" : row.Id;
            return plugins.Any(x => Matches(x, keyword) &&
                string.Equals(assignments.TryGetValue(x.Id, out string? id) && valid.Contains(id) ? id : "",
                    key, StringComparison.Ordinal));
        }).ToList();
    }

    private static string ResolveFolderName(string pluginId,
        IReadOnlyList<InstalledPluginFolder> folders, IReadOnlyDictionary<string, string> assignments)
    {
        if (!assignments.TryGetValue(pluginId, out string? id))
        {
            return InstalledPluginFolderOrganizer.UncategorizedName;
        }

        InstalledPluginFolder? folder = folders.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.Ordinal));
        return folder?.Name ?? InstalledPluginFolderOrganizer.UncategorizedName;
    }

    private static bool Matches(InstalledPluginEntry plugin, string keyword)
    {
        return plugin.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
               plugin.Description.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
               plugin.Id.Contains(keyword, StringComparison.OrdinalIgnoreCase);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
