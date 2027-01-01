using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Enums.SettingsWindow;
using ClassIslandPlus.Core.Sidebar;

namespace ClassIslandPlus.Sidebar;

[SettingsPageInfo(
    SidebarPolicy.OwnPageId,
    "侧边栏管理",
    "\uec60",
    "\uec5f",
    SettingsPageCategory.External)]
public partial class SidebarSettingsPage : SettingsPageBase
{
    private readonly SidebarPageViewModel _viewModel;

    public SidebarSettingsPage(SidebarService service)
    {
        InitializeComponent();
        _viewModel = new SidebarPageViewModel(service);
        DataContext = _viewModel;
    }

    private void ReloadButton_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        _viewModel.Reload();
    }

    private void ResetButton_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        _viewModel.ResetAll();
    }
}
