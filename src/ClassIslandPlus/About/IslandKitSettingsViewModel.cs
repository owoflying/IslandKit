using System.ComponentModel;
using System.Runtime.CompilerServices;
using ClassIslandPlus.ComponentLibrary;
using ClassIslandPlus.Marketplace;
using ClassIslandPlus.PluginFolders;

namespace ClassIslandPlus.About;

/// <summary>IslandKit 介绍/设置页的视图模型：功能开关 + 插件市场增强设置。</summary>
public sealed class IslandKitSettingsViewModel : INotifyPropertyChanged
{
    private readonly ComponentLibraryService _componentLibrary;
    private readonly InstalledPluginFolderService _pluginFolders;

    public IslandKitSettingsViewModel(
        MarketplaceService marketplace,
        ComponentLibraryService componentLibrary,
        InstalledPluginFolderService pluginFolders)
    {
        Marketplace = new MarketplaceSettingsViewModel(marketplace);
        _componentLibrary = componentLibrary;
        _pluginFolders = pluginFolders;
        _componentLibrary.Store.Changed += OnComponentLibraryChanged;
        _pluginFolders.Store.Changed += OnPluginFoldersChanged;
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

    /// <summary>是否启用已安装插件文件夹增强。</summary>
    public bool PluginFoldersEnabled
    {
        get => _pluginFolders.Store.Enabled;
        set
        {
            if (_pluginFolders.Store.Enabled == value)
            {
                return;
            }

            _pluginFolders.Store.Enabled = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(PluginFoldersStatusText));
        }
    }

    public string PluginFoldersStatusText => PluginFoldersEnabled
        ? "已启用；在【设置】→【插件】的「已安装」页签里可以管理文件夹与插件归类。"
        : "已关闭；重新打开【插件】设置页即可恢复原生界面。";

    private void OnPluginFoldersChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(PluginFoldersEnabled));
        OnPropertyChanged(nameof(PluginFoldersStatusText));
    }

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
