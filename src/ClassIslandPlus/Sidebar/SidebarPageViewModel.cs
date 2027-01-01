using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using ClassIslandPlus.Core.Sidebar;

namespace ClassIslandPlus.Sidebar;

/// <summary>侧边栏管理页面视图模型。</summary>
public sealed class SidebarPageViewModel : INotifyPropertyChanged
{
    private readonly SidebarService _service;
    private readonly List<SidebarItemViewModel> _allItems = [];
    private readonly List<SidebarGroupViewModel> _allGroups = [];
    private readonly Dictionary<string, bool> _groupExpansion = new(StringComparer.Ordinal);
    private string _searchText = "";
    private string _statusMessage = "";
    private bool _filteredEmpty;

    public SidebarPageViewModel(SidebarService service)
    {
        _service = service;
        Groups = [];
        LoadItems();
        _service.Store.Changed += (_, _) => RefreshStatus();
    }

    /// <summary>当前搜索条件下可见的分组。</summary>
    public ObservableCollection<SidebarGroupViewModel> Groups { get; }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (_searchText == value)
            {
                return;
            }

            _searchText = value ?? "";
            OnPropertyChanged();
            ApplyFilter();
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

    public int TotalCount => _allItems.Count(x => x.CanManage);

    public int ShownCount => _allItems.Count(x => x.CanManage && x.State == SidebarPageState.Shown);

    public int CollapsedCount => _allItems.Count(x => x.CanManage && x.State == SidebarPageState.Collapsed);

    public int HiddenCount => _allItems.Count(x => x.CanManage && x.State == SidebarPageState.Hidden);

    public string SummaryText =>
        $"侧边栏共 {TotalCount} 项 · 显示 {ShownCount} · 折叠 {CollapsedCount} · 隐藏 {HiddenCount}";

    public string EmptyText => TotalCount == 0
        ? "当前没有可管理的侧边栏页面。"
        : "没有匹配的页面或分组。";

    public bool IsEmpty => _filteredEmpty;

    public void ApplyFilter()
    {
        string keyword = SearchText.Trim();
        Groups.Clear();
        foreach (SidebarGroupViewModel group in _allGroups)
        {
            group.ApplyFilter(keyword);
            if (group.Items.Count > 0)
            {
                Groups.Add(group);
            }
        }

        _filteredEmpty = Groups.Count == 0;
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(EmptyText));
    }

    public void ResetAll()
    {
        bool changed = _service.ResetAll();
        RefreshStatus();
        StatusMessage = changed
            ? "已恢复全部侧边栏页面为显示状态。"
            : "当前所有侧边栏页面都已经处于显示状态。";
    }

    public void Reload()
    {
        LoadItems();
        StatusMessage = $"已重新读取侧边栏页面列表，共 {TotalCount} 项。";
    }

    public void OpenTemporarily(SidebarItemViewModel item)
    {
        if (item.IsProtected)
        {
            StatusMessage = "当前已经位于本插件的管理页面。";
            return;
        }

        bool opened = _service.OpenPageTemporarily(item.Id);
        StatusMessage = opened
            ? $"已临时打开「{item.Name}」，其侧边栏状态保持不变。"
            : $"未能临时打开「{item.Name}」，请查看应用日志。";
    }

    private void LoadItems()
    {
        _allItems.Clear();
        _allGroups.Clear();
        foreach (SidebarPageSnapshot page in _service.GetPages())
        {
            SidebarItemViewModel item = new(_service, page);
            if (item.CanManage)
            {
                _allItems.Add(item);
            }
        }

        BuildGroups();
        ApplyFilter();
        RefreshStatus();
    }

    private void BuildGroups()
    {
        // 只有本插件的管理入口固定归入【通用】分组；其它页面按注册时的真实分组展示。
        Dictionary<string, (string Name, List<SidebarItemViewModel> Items)> map = new(StringComparer.Ordinal);
        List<string> groupOrder = [];
        List<SidebarItemViewModel> ungrouped = [];

        foreach (SidebarItemViewModel item in _allItems)
        {
            string? groupId = item.GroupId;
            if (groupId == null && string.Equals(item.Id, SidebarPolicy.OwnPageId, StringComparison.Ordinal))
            {
                groupId = SidebarPolicy.GeneralGroupId;
            }

            if (groupId == null)
            {
                ungrouped.Add(item);
                continue;
            }

            if (!map.TryGetValue(groupId, out (string Name, List<SidebarItemViewModel> Items) group))
            {
                string name = item.GroupName ?? _service.GetGroupName(groupId) ?? SidebarPolicy.GeneralGroupName;
                group = (name, []);
                map[groupId] = group;
                groupOrder.Add(groupId);
            }

            group.Items.Add(item);
        }

        // “通用”分组固定排在最前。
        if (groupOrder.Remove(SidebarPolicy.GeneralGroupId))
        {
            groupOrder.Insert(0, SidebarPolicy.GeneralGroupId);
        }

        foreach (string groupId in groupOrder)
        {
            (string name, List<SidebarItemViewModel> items) = map[groupId];
            bool expanded = !_groupExpansion.TryGetValue(groupId, out bool saved) || saved;
            _allGroups.Add(new SidebarGroupViewModel(
                groupId,
                name,
                items,
                expanded,
                OnGroupExpansionChanged));
        }

        if (ungrouped.Count > 0)
        {
            const string key = "__ungrouped__";
            bool expanded = !_groupExpansion.TryGetValue(key, out bool saved) || saved;
            _allGroups.Add(new SidebarGroupViewModel(
                key,
                "未分组",
                ungrouped,
                expanded,
                OnGroupExpansionChanged));
        }
    }

    private void OnGroupExpansionChanged(string key, bool isExpanded)
    {
        _groupExpansion[key] = isExpanded;
    }

    private void RefreshStatus()
    {
        foreach (SidebarItemViewModel item in _allItems)
        {
            item.RefreshFromStore();
        }

        foreach (SidebarGroupViewModel group in _allGroups)
        {
            group.RefreshSummary();
        }

        OnPropertyChanged(nameof(TotalCount));
        OnPropertyChanged(nameof(ShownCount));
        OnPropertyChanged(nameof(CollapsedCount));
        OnPropertyChanged(nameof(HiddenCount));
        OnPropertyChanged(nameof(SummaryText));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
