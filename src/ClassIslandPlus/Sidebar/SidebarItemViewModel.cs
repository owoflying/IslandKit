using System.ComponentModel;
using System.Runtime.CompilerServices;
using ClassIslandPlus.Core.Sidebar;

namespace ClassIslandPlus.Sidebar;

/// <summary>侧边栏管理列表中的一项。</summary>
public sealed class SidebarItemViewModel : INotifyPropertyChanged
{
    private readonly SidebarService _service;
    private SidebarPageState _state;
    private bool _isBusy;

    public SidebarItemViewModel(SidebarService service, SidebarPageSnapshot snapshot)
    {
        _service = service;
        Id = snapshot.Id;
        Name = string.IsNullOrWhiteSpace(snapshot.Name) ? snapshot.Id : snapshot.Name;
        Category = snapshot.Category;
        GroupId = snapshot.GroupId;
        GroupName = snapshot.GroupId == null ? null : service.GetGroupName(snapshot.GroupId) ?? snapshot.GroupId;
        IsProtected = string.Equals(Id, SidebarPolicy.OwnPageId, StringComparison.Ordinal);
        IsShownByDefault = !snapshot.HideDefault;
        _state = service.Store.GetState(Id);
    }

    public string Id { get; }

    public string Name { get; }

    public int Category { get; }

    public string? GroupId { get; }

    public string? GroupName { get; }

    /// <summary>本插件自己的管理页面永远可见。</summary>
    public bool IsProtected { get; }

    /// <summary>注册时是否默认显示。默认隐藏的页面无需管理。</summary>
    public bool IsShownByDefault { get; }

    public bool CanManage => IsShownByDefault;

    public bool IsToggleEnabled => CanManage && !IsProtected;

    /// <summary>当前状态：显示 / 折叠 / 隐藏。</summary>
    public SidebarPageState State => _state;

    /// <summary>
    /// 供三态选择框绑定：0 = 显示，1 = 折叠，2 = 隐藏。
    /// </summary>
    public int StateIndex
    {
        get => Array.IndexOf(StateOrder, _state);
        set
        {
            if (value < 0 || value >= StateOrder.Length)
            {
                return;
            }

            SidebarPageState state = StateOrder[value];
            if (IsProtected && state != SidebarPageState.Shown)
            {
                // 受保护页面无法被隐藏或折叠，拉回显示。
                OnPropertyChanged();
                return;
            }

            if (_isBusy || _state == state)
            {
                return;
            }

            _isBusy = true;
            try
            {
                _service.SetState(Id, state);
                RefreshFromStore();
            }
            finally
            {
                _isBusy = false;
            }
        }
    }

    public string StateText => _state switch
    {
        SidebarPageState.Hidden => "隐藏",
        SidebarPageState.Collapsed => "折叠",
        _ => "显示"
    };

    public string OpenButtonText => IsProtected
        ? "当前页"
        : _state == SidebarPageState.Hidden
            ? "临时打开"
            : "打开";

    public bool CanOpen => !IsProtected;

    public string StateHint => _state switch
    {
        SidebarPageState.Hidden => "已从侧边栏隐藏。页面本身没有被卸载，仍可用“临时打开”访问。",
        SidebarPageState.Collapsed => "已归入侧边栏的“折叠”分组。",
        _ => "正在 ClassIsland 的侧边栏中显示。"
    };

    public string ProtectionHint => IsProtected
        ? "这是 ClassIsland+ 的管理入口，固定在【通用】分组中，无法隐藏或折叠。"
        : "可设为显示、折叠或隐藏。隐藏后仍可通过本页的“临时打开”访问，不会影响页面注册和设置。";

    /// <summary>外部设置变化后同步本项的状态。</summary>
    public void RefreshFromStore()
    {
        SidebarPageState state = _service.Store.GetState(Id);
        if (_state == state)
        {
            return;
        }

        _state = state;
        OnPropertyChanged(nameof(State));
        OnPropertyChanged(nameof(StateIndex));
        OnPropertyChanged(nameof(StateText));
        OnPropertyChanged(nameof(OpenButtonText));
        OnPropertyChanged(nameof(StateHint));
        OnPropertyChanged(nameof(ProtectionHint));
    }

    private static readonly SidebarPageState[] StateOrder =
    [
        SidebarPageState.Shown,
        SidebarPageState.Collapsed,
        SidebarPageState.Hidden
    ];

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
