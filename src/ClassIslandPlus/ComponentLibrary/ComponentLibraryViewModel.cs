using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using ClassIsland.Core.Attributes;
using ClassIslandPlus.Core.Components;

namespace ClassIslandPlus.ComponentLibrary;

/// <summary>
/// 组件库增强视图模型：负责搜索、来源插件筛选、自定义文件夹与组件归类。
/// 编辑模式的组件库抽屉和设置页的“组件库”页签共用这套逻辑。
/// </summary>
public sealed class ComponentLibraryViewModel : INotifyPropertyChanged
{
    private readonly ComponentLibraryService _service;
    private readonly Dictionary<string, bool> _expansion = new(StringComparer.Ordinal);
    private IReadOnlyList<ComponentEntry> _entries = [];
    private string _searchText = "";
    private string _sourceFilterId = "";
    private ComponentSource? _selectedSource;
    private string _newFolderName = "";
    private string _statusMessage = "";
    private bool _isEmpty;
    private bool _isAddButtonVisible;

    /// <param name="service">组件库服务。</param>
    public ComponentLibraryViewModel(ComponentLibraryService service)
    {
        _service = service;
        Groups = [];
        Sources = [];
        _service.Store.Changed += OnStoreChanged;
        Reload();
    }

    /// <summary>
    /// 当前工具面点击“添加”时的动作。为 null 时不显示“添加”按钮（例如只能拖拽的界面）。
    /// </summary>
    public Action<ComponentInfo>? AddAction { get; private set; }

    /// <summary>更新“添加”动作与按钮可见性。</summary>
    public void SetAddAction(Action<ComponentInfo>? addAction)
    {
        AddAction = addAction;
        IsAddButtonVisible = addAction != null;
    }

    public ObservableCollection<ComponentLibraryGroupViewModel> Groups { get; }

    /// <summary>可选的来源插件，第一项为“全部来源”。</summary>
    public ObservableCollection<ComponentSource> Sources { get; }

    public string SearchText
    {
        get => _searchText;
        set
        {
            string text = value ?? "";
            if (_searchText == text)
            {
                return;
            }

            _searchText = text;
            OnPropertyChanged();
            RebuildGroups();
        }
    }

    /// <summary>当前选中的来源插件筛选，null 或“全部来源”表示不过滤。</summary>
    public ComponentSource? SelectedSource
    {
        get => _selectedSource;
        set
        {
            if (value == null)
            {
                // 重建来源列表时会短暂清空选择，保持原筛选不变。
                return;
            }

            string id = value.Id ?? "";
            _selectedSource = value;
            OnPropertyChanged();
            if (string.Equals(_sourceFilterId, id, StringComparison.Ordinal))
            {
                return;
            }

            _sourceFilterId = id;
            RebuildGroups();
        }
    }

    public string NewFolderName
    {
        get => _newFolderName;
        set
        {
            string text = value ?? "";
            if (_newFolderName == text)
            {
                return;
            }

            _newFolderName = text;
            OnPropertyChanged();
        }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set
        {
            if (_statusMessage == value)
            {
                return;
            }

            _statusMessage = value;
            OnPropertyChanged();
        }
    }

    public bool IsEmpty
    {
        get => _isEmpty;
        private set
        {
            if (_isEmpty == value)
            {
                return;
            }

            _isEmpty = value;
            OnPropertyChanged();
        }
    }

    public bool HasStatus => !string.IsNullOrEmpty(_statusMessage);

    /// <summary>
    /// 是否显示每条组件的“添加”按钮。编辑模式里只有打开抽屉时指定了目标列表才显示。
    /// </summary>
    public bool IsAddButtonVisible
    {
        get => _isAddButtonVisible;
        set
        {
            if (_isAddButtonVisible == value)
            {
                return;
            }

            _isAddButtonVisible = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HintText));
            RebuildGroups();
        }
    }

    public string HintText => _isAddButtonVisible
        ? "选择要添加的组件并点击“添加”，也可以把组件拖到主界面上。"
        : "将组件拖动到主界面上即可添加组件。";

    public string SummaryText =>
        $"共 {_entries.Count} 个组件 · 显示 {Groups.Count} 个文件夹";

    public string EmptyText => _entries.Count == 0
        ? "当前没有已注册的组件。"
        : "没有匹配的组件。可以调整搜索关键词或来源插件筛选。";

    /// <summary>重新从注册表读取组件列表。</summary>
    public void Reload()
    {
        _entries = _service.GetEntries();
        RebuildSources();
        RebuildGroups();
    }

    public bool AddFolder()
    {
        string name = NewFolderName.Trim();
        if (name.Length == 0)
        {
            StatusMessage = "请输入文件夹名称。";
            return false;
        }

        string? id = _service.Store.AddFolder(name);
        if (id == null)
        {
            StatusMessage = $"无法创建文件夹“{name}”：名称不能为空，也不能与已有文件夹重复。";
            return false;
        }

        _expansion[id] = true;
        NewFolderName = "";
        StatusMessage = $"已创建文件夹“{name}”。";
        return true;
    }

    public void RemoveFolder(ComponentLibraryGroupViewModel group)
    {
        if (!group.IsCustom)
        {
            return;
        }

        if (_service.Store.RemoveFolder(group.Key))
        {
            _expansion.Remove(group.Key);
            StatusMessage = $"已删除文件夹“{group.Name}”，其中的组件已恢复按插件自动归类。";
        }
    }

    public void CommitRename(ComponentLibraryGroupViewModel group)
    {
        if (!group.IsCustom)
        {
            group.IsRenaming = false;
            return;
        }

        group.IsRenaming = false;
        string name = group.EditName.Trim();
        if (name.Length == 0)
        {
            group.EditName = group.Name;
            StatusMessage = "文件夹名称不能为空。";
            return;
        }

        if (string.Equals(name, group.Name, StringComparison.Ordinal))
        {
            return;
        }

        StatusMessage = _service.Store.RenameFolder(group.Key, name)
            ? $"已将文件夹重命名为“{name}”。"
            : $"无法把文件夹重命名为“{name}”：名称不能为空，也不能与已有文件夹重复。";
    }

    public void CancelRename(ComponentLibraryGroupViewModel group)
    {
        group.EditName = group.Name;
        group.IsRenaming = false;
    }

    /// <summary>点击“添加”按钮：把组件加入当前目标列表（如果这个界面支持）。</summary>
    public void AddComponent(ComponentLibraryItemViewModel item)
    {
        if (AddAction == null || !_isAddButtonVisible)
        {
            StatusMessage = "当前界面没有选择要添加到的组件列表。";
            return;
        }

        if (item.ComponentInfo == null || item.ComponentInfo.ComponentType == null)
        {
            StatusMessage = $"无法添加「{item.Name}」：找不到这个组件的类型信息。";
            return;
        }

        try
        {
            AddAction(item.ComponentInfo);
            StatusMessage = $"已添加「{item.Name}」。";
        }
        catch (Exception ex)
        {
            StatusMessage = $"添加「{item.Name}」失败：{ex.Message}";
        }
    }

    /// <summary>把组件归类到指定文件夹；option.Id 为 null 表示恢复自动归类。</summary>
    public void AssignFolder(ComponentLibraryItemViewModel item, ComponentFolderOption option)
    {
        bool changed = _service.Store.Assign(item.Id, option.Id);
        if (!changed)
        {
            return;
        }

        if (option.Id != null)
        {
            _expansion[option.Id] = true;
        }

        StatusMessage = option.Id == null
            ? $"已将「{item.Name}」恢复为按插件自动归类。"
            : $"已将「{item.Name}」归类到文件夹「{option.Name}」。";
    }

    private void OnStoreChanged(object? sender, EventArgs e)
    {
        // 存储变更可能发生在下拉框选择回调里，异步重建列表，避免在事件处理中同步替换控件树。
        Avalonia.Threading.Dispatcher.UIThread.Post(Reload, Avalonia.Threading.DispatcherPriority.Background);
    }

    private void RebuildSources()
    {
        IReadOnlyList<ComponentSource> sources = ComponentLibraryOrganizer.GetSources(_entries);
        Sources.Clear();
        Sources.Add(new ComponentSource("", "全部来源", _entries.Count));
        foreach (ComponentSource source in sources)
        {
            Sources.Add(source);
        }

        if (_sourceFilterId.Length > 0 &&
            sources.All(x => !string.Equals(x.Id, _sourceFilterId, StringComparison.Ordinal)))
        {
            _sourceFilterId = "";
        }

        _selectedSource = Sources.FirstOrDefault(x => string.Equals(x.Id, _sourceFilterId, StringComparison.Ordinal))
                          ?? Sources[0];
        OnPropertyChanged(nameof(SelectedSource));
    }

    private void RebuildGroups()
    {
        IReadOnlyList<ComponentFolderDefinition> folders = _service.Store.GetFolders();
        IReadOnlyDictionary<string, string> assignments = _service.Store.GetAssignments();

        List<ComponentFolderOption> folderOptions =
        [
            new ComponentFolderOption(null, "按插件自动归类")
        ];
        folderOptions.AddRange(folders.Select(f => new ComponentFolderOption(f.Id, f.Name)));

        IReadOnlyList<ComponentGroup> groups = ComponentLibraryOrganizer.BuildGroups(
            _entries,
            folders,
            assignments,
            SearchText,
            _sourceFilterId.Length == 0 ? null : _sourceFilterId);

        Groups.Clear();
        foreach (ComponentGroup group in groups)
        {
            List<ComponentLibraryItemViewModel> items = [];
            foreach (ComponentEntry entry in group.Items)
            {
                ComponentInfo? info = _service.FindComponentInfo(entry.Id);
                string? assigned = assignments.TryGetValue(entry.Id, out string? folderId) ? folderId : null;
                ComponentFolderOption selected =
                    folderOptions.FirstOrDefault(x => string.Equals(x.Id, assigned, StringComparison.Ordinal))
                    ?? folderOptions[0];
                items.Add(new ComponentLibraryItemViewModel(
                    entry,
                    info,
                    folderOptions,
                    selected,
                    showAddButton: AddAction != null && _isAddButtonVisible,
                    onFolderChanged: OnItemFolderChanged));
            }

            bool expanded = !_expansion.TryGetValue(group.Key, out bool saved) || saved;
            Groups.Add(new ComponentLibraryGroupViewModel(
                group,
                items,
                expanded,
                (g, value) => _expansion[g.Key] = value));
        }

        IsEmpty = Groups.Count == 0;
        OnPropertyChanged(nameof(SummaryText));
        OnPropertyChanged(nameof(EmptyText));
    }

    private void OnItemFolderChanged(ComponentLibraryItemViewModel item, ComponentFolderOption option)
    {
        // 先保存归类，列表会在 Store.Changed 的异步回调中重建。
        AssignFolder(item, option);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
