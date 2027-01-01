using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace ClassIslandPlus.Sidebar;

/// <summary>管理页中的一个原分组（例如“通用”“主界面”“ExtraIsland”）。</summary>
public sealed class SidebarGroupViewModel : INotifyPropertyChanged
{
    private readonly List<SidebarItemViewModel> _allItems;
    private readonly Action<string, bool>? _expansionChanged;
    private bool _isExpanded;
    private int _shownCount;
    private int _collapsedCount;
    private int _hiddenCount;

    public SidebarGroupViewModel(
        string key,
        string name,
        IEnumerable<SidebarItemViewModel> items,
        bool isExpanded,
        Action<string, bool>? expansionChanged = null)
    {
        Key = key;
        Name = name;
        _allItems = items.ToList();
        _isExpanded = isExpanded;
        _expansionChanged = expansionChanged;
        Items = [];
        ApplyFilter("");
    }

    public string Key { get; }

    public string Name { get; }

    /// <summary>当前搜索条件下显示的条目。</summary>
    public ObservableCollection<SidebarItemViewModel> Items { get; }

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded == value)
            {
                return;
            }

            _isExpanded = value;
            OnPropertyChanged();
            _expansionChanged?.Invoke(Key, _isExpanded);
        }
    }

    public int ShownCount => _shownCount;

    public int CollapsedCount => _collapsedCount;

    public int HiddenCount => _hiddenCount;

    public string SummaryText =>
        $"{Items.Count} 项 · 显示 {_shownCount} · 折叠 {_collapsedCount} · 隐藏 {_hiddenCount}";

    /// <summary>按关键词过滤组内条目。关键词匹配分组名时显示整组。</summary>
    public void ApplyFilter(string keyword)
    {
        bool groupMatches = keyword.Length > 0 &&
                            Name.Contains(keyword, StringComparison.OrdinalIgnoreCase);

        Items.Clear();
        foreach (SidebarItemViewModel item in _allItems)
        {
            if (groupMatches || Matches(item, keyword))
            {
                Items.Add(item);
            }
        }

        RefreshSummary();
    }

    public void RefreshSummary()
    {
        int shown = 0;
        int collapsed = 0;
        int hidden = 0;
        foreach (SidebarItemViewModel item in Items)
        {
            switch (item.State)
            {
                case Core.Sidebar.SidebarPageState.Collapsed:
                    collapsed++;
                    break;
                case Core.Sidebar.SidebarPageState.Hidden:
                    hidden++;
                    break;
                default:
                    shown++;
                    break;
            }
        }

        _shownCount = shown;
        _collapsedCount = collapsed;
        _hiddenCount = hidden;
        OnPropertyChanged(nameof(ShownCount));
        OnPropertyChanged(nameof(CollapsedCount));
        OnPropertyChanged(nameof(HiddenCount));
        OnPropertyChanged(nameof(SummaryText));
    }

    private static bool Matches(SidebarItemViewModel item, string keyword)
    {
        if (keyword.Length == 0)
        {
            return true;
        }

        return item.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
               item.Id.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
               (item.GroupName?.Contains(keyword, StringComparison.OrdinalIgnoreCase) ?? false);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
