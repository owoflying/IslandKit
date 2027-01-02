using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using ClassIslandPlus.Core.PluginFolders;
using FluentAvalonia.UI.Controls;

namespace ClassIslandPlus.PluginFolders;

/// <summary>
/// 已安装插件文件夹视图：桌面文件夹图标格子，配置按钮直接放在文件夹上，
/// 插件右键即可归类，不再要求先选择文件夹和插件。
/// </summary>
public partial class InstalledPluginFoldersView : UserControl
{
    private string? _openFolderId;

    public InstalledPluginFoldersView()
    {
        InitializeComponent();
    }

    public InstalledPluginFoldersViewModel? ViewModel => DataContext as InstalledPluginFoldersViewModel;

    /// <summary>绑定服务。重复调用只刷新数据。</summary>
    public void Attach(InstalledPluginFolderService service)
    {
        if (DataContext is InstalledPluginFoldersViewModel existing)
        {
            existing.Refresh();
            return;
        }

        DataContext = new InstalledPluginFoldersViewModel(service);
    }

    private async void SearchButton_OnClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            TextBox box = new() { Watermark = "插件名称、描述或 ID…" };
            ContentDialog dialog = new()
            {
                Title = "搜索插件",
                Content = box,
                PrimaryButtonText = "搜索",
                SecondaryButtonText = "清除",
                CloseButtonText = "取消",
                DefaultButton = ContentDialogButton.Primary
            };
            box.KeyDown += (_, args) =>
            {
                if (args.Key == Key.Enter)
                {
                    ViewModel?.SetKeyword(box.Text ?? "");
                    dialog.Hide();
                }
            };
            ContentDialogResult result = await dialog.ShowAsync();
            if (result == ContentDialogResult.Primary)
            {
                ViewModel?.SetKeyword(box.Text ?? "");
            }
            else if (result == ContentDialogResult.Secondary)
            {
                ViewModel?.SetKeyword("");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[IslandKit] 搜索插件失败：{ex.Message}");
        }
    }

    private async void NewFolderButton_OnClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            TextBox box = new() { Watermark = "文件夹名称" };
            ContentDialog dialog = new()
            {
                Title = "新建文件夹",
                Content = box,
                PrimaryButtonText = "新建",
                CloseButtonText = "取消",
                DefaultButton = ContentDialogButton.Primary
            };
            if (await dialog.ShowAsync() == ContentDialogResult.Primary &&
                !string.IsNullOrWhiteSpace(box.Text))
            {
                ViewModel?.CreateFolder(box.Text.Trim());
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[IslandKit] 新建文件夹失败：{ex.Message}");
        }
    }

    /// <summary>左键打开文件夹；右键只弹菜单。</summary>
    private void FolderTile_OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control { DataContext: PluginFolderRow row })
        {
            return;
        }

        if (e.GetCurrentPoint(sender as Control).Properties.IsRightButtonPressed)
        {
            ShowFolderMenu(row, (Control)sender!);
            e.Handled = true;
            return;
        }

        OpenFolder(row);
        e.Handled = true;
    }

    private void RenameFolderButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: PluginFolderRow row })
        {
            _ = RenameFolderAsync(row);
            e.Handled = true;
        }
    }

    private void DeleteFolderButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: PluginFolderRow row })
        {
            _ = DeleteFolderAsync(row);
            e.Handled = true;
        }
    }

    private async System.Threading.Tasks.Task RenameFolderAsync(PluginFolderRow row)
    {
        try
        {
            ContentDialog dialog = new()
            {
                Title = "重命名文件夹",
                Content = new TextBox { Text = row.Name, Watermark = "文件夹名称" },
                PrimaryButtonText = "保存",
                CloseButtonText = "取消",
                DefaultButton = ContentDialogButton.Primary
            };
            if (await dialog.ShowAsync() == ContentDialogResult.Primary &&
                dialog.Content is TextBox box && !string.IsNullOrWhiteSpace(box.Text))
            {
                ViewModel?.RenameFolder(row.Id, box.Text.Trim());
                if (string.Equals(_openFolderId, row.Id, StringComparison.Ordinal))
                {
                    FolderTitle.Text = box.Text.Trim();
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[IslandKit] 重命名文件夹失败：{ex.Message}");
        }
    }

    private async System.Threading.Tasks.Task DeleteFolderAsync(PluginFolderRow row)
    {
        try
        {
            bool ok = await ClassIsland.Core.Helpers.UI.ContentDialogHelper.ShowConfirmationDialog(
                "删除文件夹",
                $"确定删除「{row.Name}」吗？其中的插件不会被卸载，只会恢复为未分类。",
                positiveText: "删除", negativeText: "取消");
            if (ok)
            {
                ViewModel?.DeleteFolder(row.Id);
                FolderContentHost.IsVisible = false;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[IslandKit] 删除文件夹失败：{ex.Message}");
        }
    }

    private void ShowFolderMenu(PluginFolderRow row, Control target)
    {
        MenuFlyout flyout = new();
        if (row.IsCustom)
        {
            MenuItem rename = new() { Header = "重命名" };
            rename.Click += (_, _) => _ = RenameFolderAsync(row);
            flyout.Items.Add(rename);
            MenuItem delete = new() { Header = "删除文件夹" };
            delete.Click += (_, _) => _ = DeleteFolderAsync(row);
            flyout.Items.Add(delete);
        }
        else
        {
            flyout.Items.Add(new MenuItem { Header = row.CountText, IsEnabled = false });
        }

        flyout.ShowAt(target);
    }

    private void OpenFolder(PluginFolderRow row)
    {
        _openFolderId = row.Id;
        FolderTitle.Text = row.Name;
        string key = string.Equals(row.Id, ClassIslandPlus.Core.PluginFolders.InstalledPluginFolderOrganizer.UncategorizedKey,
            StringComparison.Ordinal) ? "" : row.Id;
        PluginItemsControl.ItemsSource = ViewModel?.PluginsInFolder(key);
        FolderContentHost.IsVisible = true;
    }

    private void CloseFolderButton_OnClick(object? sender, RoutedEventArgs e)
    {
        FolderContentHost.IsVisible = false;
        _openFolderId = null;
    }

    /// <summary>右键插件：直接选择目标文件夹完成归类。</summary>
    private void PluginTile_OnContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (sender is not Control { DataContext: PluginTileRow row } control || ViewModel == null)
        {
            return;
        }

        MenuFlyout flyout = new();
        MenuItem root = new() { Header = "归类到文件夹" };
        MenuItem uncategorized = new()
        {
            Header = "未分类",
            ToggleType = MenuItemToggleType.Radio,
            IsChecked = string.Equals(row.FolderName, "未分类", StringComparison.Ordinal)
        };
        uncategorized.Click += (_, _) => ViewModel.Assign(row.Id, "");
        root.Items.Add(uncategorized);

        foreach (InstalledPluginFolder folder in ViewModel.GetFolders())
        {
            MenuItem item = new()
            {
                Header = folder.Name,
                ToggleType = MenuItemToggleType.Radio,
                IsChecked = string.Equals(row.FolderName, folder.Name, StringComparison.Ordinal)
            };
            string id = folder.Id;
            item.Click += (_, _) => ViewModel.Assign(row.Id, id);
            root.Items.Add(item);
        }

        flyout.Items.Add(root);
        flyout.ShowAt(control);
        e.Handled = true;
    }
}
