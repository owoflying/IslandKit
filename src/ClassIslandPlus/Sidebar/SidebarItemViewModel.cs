using System.ComponentModel;
using System.Runtime.CompilerServices;
using ClassIslandPlus.Core.Sidebar;

namespace ClassIslandPlus.Sidebar;

/// <summary>侧边栏管理列表中的一项。</summary>
public sealed class SidebarItemViewModel : INotifyPropertyChanged
{
    private readonly SidebarService _service;
    private bool _isHidden;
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
        _isHidden = service.Store.IsHidden(Id);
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

    public string ProtectionHint => IsProtected ? "管理入口，始终显示" : "已隐藏（仍可通过链接访问）";

    public bool IsHidden
    {
        get => _isHidden;
        set
        {
            if (IsProtected && value)
            {
                // Toggle 切到“隐藏”时强制拉回可见。
                if (_isHidden)
                {
                    return;
                }

                _isHidden = false;
                OnPropertyChanged();
                return;
            }

            if (_isBusy || _isHidden == value)
            {
                return;
            }

            _isBusy = true;
            try
            {
                bool changed = _service.SetHidden(Id, value);
                _isHidden = changed ? value : _service.Store.IsHidden(Id);
                OnPropertyChanged();
                OnPropertyChanged(nameof(StatusText));
            }
            finally
            {
                _isBusy = false;
            }
        }
    }

    public string StatusText => IsProtected ? "始终显示" : IsHidden ? "已隐藏" : "显示中";

    public string GroupDisplay => GroupName == null ? "未分组" : $"分组：{GroupName}";

    /// <summary>外部设置变化后同步本项的隐藏状态。</summary>
    public void RefreshFromStore()
    {
        bool hidden = _service.Store.IsHidden(Id);
        if (_isHidden == hidden)
        {
            return;
        }

        _isHidden = hidden;
        OnPropertyChanged(nameof(IsHidden));
        OnPropertyChanged(nameof(StatusText));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
