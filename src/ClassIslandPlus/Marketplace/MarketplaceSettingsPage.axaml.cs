using Avalonia.Interactivity;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Enums.SettingsWindow;
using ClassIslandPlus.Core.Sidebar;

namespace ClassIslandPlus.Marketplace;

/// <summary>插件市场增强的设置页面（可选启用、免责声明、来源致谢）。</summary>
[Group(SidebarPolicy.GeneralGroupId)]
[SettingsPageInfo(
    SidebarPolicy.MarketplacePageId,
    "插件市场增强",
    "\uea37",
    "\uea36",
    SettingsPageCategory.External)]
public partial class MarketplaceSettingsPage : SettingsPageBase
{
    public MarketplaceSettingsPage(MarketplaceService service)
    {
        InitializeComponent();
        DataContext = new MarketplaceSettingsViewModel(service);
    }

    private MarketplaceSettingsViewModel? ViewModel => DataContext as MarketplaceSettingsViewModel;

    private void RefreshButton_OnClick(object? sender, RoutedEventArgs e)
    {
        _ = ViewModel?.RefreshAsync();
    }

    private void OpenWebsiteButton_OnClick(object? sender, RoutedEventArgs e)
    {
        ViewModel?.OpenWebsite();
    }
}
