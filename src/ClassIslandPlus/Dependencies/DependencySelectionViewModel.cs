using System.ComponentModel;
using System.Runtime.CompilerServices;
using ClassIslandPlus.Core.Dependencies;
using FluentAvalonia.UI.Controls;

namespace ClassIslandPlus.Dependencies;

/// <summary>依赖选择窗口中的一行。</summary>
public sealed class DependencySelectionRow : INotifyPropertyChanged
{
    private bool _isSelected;

    public DependencySelectionRow(DependencySelectionItem item, Action<string> onOpenDetails)
    {
        Item = item;
        OnOpenDetails = onOpenDetails;
        _isSelected = item.IsSelectedByDefault;
    }

    public DependencySelectionItem Item { get; }

    public Action<string> OnOpenDetails { get; }

    public string Id => Item.Id;

    public string Name => string.IsNullOrWhiteSpace(Item.Name) ? Item.Id : Item.Name;

    public string Version => Item.Version;

    public string KindText => Item.IsInstalled
        ? "已安装"
        : Item.IsRequired ? "必选依赖" : "可选依赖";

    public string DepthText => Item.Depth > 1 ? $"第 {Item.Depth} 层依赖" : "直接依赖";

    public bool IsDisabled => Item.IsInstalled || !Item.IsResolvable;

    public string HintText => Item.IsInstalled
        ? "已安装，不会重复下载"
        : !Item.IsResolvable
            ? "市场中找不到此插件，无法自动下载"
            : Item.IsRequired
                ? "建议安装；取消勾选可能导致主插件无法使用"
                : "可选，不安装不影响基本使用";

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value)
            {
                return;
            }

            _isSelected = value;
            OnPropertyChanged();
        }
    }

    public void OpenDetails() => OnOpenDetails(Item.Id);

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}

/// <summary>依赖选择窗口的视图模型。</summary>
public sealed class DependencySelectionViewModel
{
    public DependencySelectionViewModel(
        IReadOnlyList<DependencySelectionItem> items,
        string rootId,
        Action<string> onOpenDetails)
    {
        RootId = rootId;
        Rows = items.Select(x => new DependencySelectionRow(x, onOpenDetails)).ToArray();
    }

    public string RootId { get; }

    public IReadOnlyList<DependencySelectionRow> Rows { get; }

    public bool HasOptional => Rows.Any(x => !x.Item.IsRequired && !x.Item.IsInstalled);

    public bool HasUnresolvable => Rows.Any(x => !x.Item.IsResolvable);

    public bool IsConfirmed { get; set; }
}
