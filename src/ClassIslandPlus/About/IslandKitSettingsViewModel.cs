using System.ComponentModel;
using System.Runtime.CompilerServices;
using ClassIslandPlus.ComponentLibrary;
using ClassIslandPlus.Marketplace;

namespace ClassIslandPlus.About;

/// <summary>IslandKit 介绍/设置页的视图模型：功能开关 + 插件市场增强设置。</summary>
public sealed class IslandKitSettingsViewModel : INotifyPropertyChanged
{
    private readonly ComponentLibraryService _componentLibrary;

    public IslandKitSettingsViewModel(
        MarketplaceService marketplace,
        ComponentLibraryService componentLibrary)
    {
        Marketplace = new MarketplaceSettingsViewModel(marketplace);
        _componentLibrary = componentLibrary;
        _componentLibrary.Store.Changed += OnComponentLibraryChanged;
    }

    /// <summary>插件市场增强的设置。</summary>
    public MarketplaceSettingsViewModel Marketplace { get; }

    public string AboutUrl => MarketplaceService.AboutUrl;

    public string ProjectUrl => MarketplaceService.ProjectUrl;

    /// <summary>是否启用组件库增强（搜索、来源筛选、文件夹归类、添加指示器）。</summary>
    public bool ComponentLibraryEnabled
    {
        get => _componentLibrary.Store.Enabled;
        set
        {
            if (_componentLibrary.Store.Enabled == value)
            {
                return;
            }

            _componentLibrary.Store.Enabled = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ComponentLibraryStatusText));
        }
    }

    public string ComponentLibraryStatusText => ComponentLibraryEnabled
        ? "组件库增强已启用；关闭后需要重新打开【组件】设置页或编辑模式抽屉才会恢复为原生界面。"
        : "组件库增强已关闭；重新打开【组件】设置页或编辑模式抽屉即可恢复为 ClassIsland 原生组件库。";

    private void OnComponentLibraryChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(ComponentLibraryEnabled));
        OnPropertyChanged(nameof(ComponentLibraryStatusText));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
