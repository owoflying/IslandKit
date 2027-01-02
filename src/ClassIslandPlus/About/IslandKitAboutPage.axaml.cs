using Avalonia.Interactivity;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Enums.SettingsWindow;
using ClassIslandPlus.ComponentLibrary;
using ClassIslandPlus.Core.Sidebar;
using ClassIslandPlus.Marketplace;
using ClassIslandPlus.PluginFolders;

namespace ClassIslandPlus.About;

/// <summary>IslandKit 介绍/设置页：功能入口说明 + 插件市场增强设置。</summary>
[SettingsPageInfo(
    SidebarPolicy.AboutPageId,
    "IslandKit",
    "\uea37",
    "\uea36",
    SettingsPageCategory.External)]
public partial class IslandKitAboutPage : SettingsPageBase
{
    public IslandKitAboutPage(
        MarketplaceService service,
        ComponentLibraryService componentLibrary,
        InstalledPluginFolderService pluginFolders)
    {
        InitializeComponent();
        DataContext = new IslandKitSettingsViewModel(service, componentLibrary, pluginFolders);
    }

    private MarketplaceSettingsViewModel? ViewModel =>
        (DataContext as IslandKitSettingsViewModel)?.Marketplace;

    private void RefreshButton_OnClick(object? sender, RoutedEventArgs e)
    {
        _ = ViewModel?.RefreshAsync();
    }

    private void OpenWebsiteButton_OnClick(object? sender, RoutedEventArgs e)
    {
        ViewModel?.OpenWebsite();
    }
}
