using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using ClassIslandPlus.Core.Sidebar;

namespace ClassIslandPlus.Sidebar;

/// <summary>侧边栏管理页面视图模型。</summary>
public sealed class SidebarPageViewModel : INotifyPropertyChanged
{
    private readonly SidebarService _service;
    private string _searchText = "";
    private string _statusMessage = "";

    public SidebarPageViewModel(SidebarService service)
    {
        _service = service;
        AllItems = [];
        FilteredItems = [];
        LoadItems();
        _service.Store.Changed += (_, _) => RefreshStatus();
    }

    public ObservableCollection<SidebarItemViewModel> AllItems { get; }

    public ObservableCollection<SidebarItemViewModel> FilteredItems { get; }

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

    public int TotalCount => AllItems.Count(x => x.CanManage);

    public int HiddenCount => AllItems.Count(x => x.CanManage && x.IsHidden);

    public string SummaryText => $"侧边栏共 {TotalCount} 项，已隐藏 {HiddenCount} 项";

    public string EmptyText => AllItems.Count(x => x.CanManage) == 0
        ? "当前没有可管理的侧边栏页面。"
        : "没有匹配的页面。";

    public bool IsEmpty => FilteredItems.Count == 0;

    public void ApplyFilter()
    {
        string keyword = SearchText.Trim();
        IEnumerable<SidebarItemViewModel> query = AllItems.Where(x => x.CanManage);
        if (keyword.Length > 0)
        {
            query = query.Where(x =>
                x.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                x.Id.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                (x.GroupName?.Contains(keyword, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        FilteredItems.Clear();
        foreach (SidebarItemViewModel item in query)
        {
            FilteredItems.Add(item);
        }

        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(EmptyText));
    }

    public void ResetAll()
    {
        if (_service.ResetAll())
        {
            RefreshStatus();
            StatusMessage = "已恢复全部侧边栏页面。";
        }
        else
        {
            StatusMessage = "当前没有隐藏任何页面。";
        }
    }

    public void Reload()
    {
        LoadItems();
        RefreshStatus();
        StatusMessage = "已重新读取侧边栏页面列表。";
    }

    private void LoadItems()
    {
        AllItems.Clear();
        foreach (SidebarPageSnapshot page in _service.GetPages())
        {
            AllItems.Add(new SidebarItemViewModel(_service, page));
        }

        ApplyFilter();
        RefreshStatus();
    }

    private void RefreshStatus()
    {
        OnPropertyChanged(nameof(TotalCount));
        OnPropertyChanged(nameof(HiddenCount));
        OnPropertyChanged(nameof(SummaryText));
        foreach (SidebarItemViewModel item in AllItems)
        {
            item.RefreshFromStore();
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
