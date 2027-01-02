using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using ClassIsland.Core.Attributes;
using FluentAvalonia.UI.Controls;

namespace ClassIslandPlus.ComponentLibrary;

/// <summary>
/// 共享的组件库界面：搜索、按来源插件筛选、自定义文件夹与归类。
/// 用于编辑模式的“组件库”抽屉和设置页的“组件库”页签。
/// </summary>
public partial class ComponentLibraryView : UserControl
{
    private ComponentLibraryGroupViewModel? _openFolder;

    public ComponentLibraryView()
    {
        InitializeComponent();
    }

    public ComponentLibraryViewModel? ViewModel => DataContext as ComponentLibraryViewModel;

    /// <summary>绑定服务。重复调用只刷新列表，不会丢失当前的搜索与展开状态。</summary>
    public void Attach(ComponentLibraryService service)
    {
        if (DataContext is ComponentLibraryViewModel existing)
        {
            existing.Reload();
            return;
        }

        DataContext = new ComponentLibraryViewModel(service);
    }

    /// <summary>设置点击“添加”时执行的动作（null 表示不显示“添加”按钮）。</summary>
    public void SetAddAction(Action<ComponentInfo>? addAction)
    {
        ViewModel?.SetAddAction(addAction);
    }

    /// <summary>「搜索」小按钮：弹窗输入关键词，实时过滤。</summary>
    private async void SearchButton_OnClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            TextBox box = new()
            {
                Text = ViewModel?.SearchText ?? "",
                Watermark = "组件名称、描述、ID 或插件…"
            };
            ContentDialog dialog = new()
            {
                Title = "搜索组件",
                Content = box,
                PrimaryButtonText = "搜索",
                SecondaryButtonText = "清除搜索",
                CloseButtonText = "取消",
                DefaultButton = ContentDialogButton.Primary
            };
            box.KeyDown += (_, args) =>
            {
                if (args.Key == Key.Enter && ViewModel != null)
                {
                    ViewModel.SearchText = box.Text ?? "";
                    dialog.Hide();
                }
            };
            ContentDialogResult result = await dialog.ShowAsync();
            if (ViewModel == null)
            {
                return;
            }

            switch (result)
            {
                case ContentDialogResult.Primary:
                    ViewModel.SearchText = box.Text ?? "";
                    break;
                case ContentDialogResult.Secondary:
                    ViewModel.SearchText = "";
                    break;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[IslandKit] 搜索组件失败：{ex.Message}");
        }
    }

    /// <summary>「新建文件夹」小按钮：弹窗输入名称。</summary>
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
            if (await dialog.ShowAsync() == ContentDialogResult.Primary && ViewModel != null)
            {
                ViewModel.NewFolderName = box.Text ?? "";
                ViewModel.AddFolder();
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[IslandKit] 新建文件夹失败：{ex.Message}");
        }
    }

    private void ReloadButton_OnClick(object? sender, RoutedEventArgs e)
    {
        ViewModel?.Reload();
    }

    private void AddComponentButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: ComponentLibraryItemViewModel item })
        {
            ViewModel?.AddComponent(item);
            e.Handled = true;
        }
    }

    private bool _suppressFolderOpen;

    /// <summary>点击文件夹图标：左键打开该文件夹，显示其中的组件图标。</summary>
    private void FolderTile_OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control { DataContext: ComponentLibraryGroupViewModel group })
        {
            return;
        }

        // 右键交给 ContextRequested 处理，只弹菜单不打开文件夹。
        if (e.GetCurrentPoint(sender as Control).Properties.IsRightButtonPressed || _suppressFolderOpen)
        {
            return;
        }

        OpenFolder(group);
        e.Handled = true;
    }

    private void FolderTile_OnContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (sender is Control { DataContext: ComponentLibraryGroupViewModel group } control)
        {
            _suppressFolderOpen = true;
            ShowFolderMenu(group, control);
            FolderContentHost.IsVisible = false;
            e.Handled = true;
            _suppressFolderOpen = false;
        }
    }

    private void CloseFolderButton_OnClick(object? sender, RoutedEventArgs e)
    {
        FolderContentHost.IsVisible = false;
    }

    private void FolderManageButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control control && _openFolder != null)
        {
            ShowFolderMenu(_openFolder, control);
        }
    }

    private void OpenFolder(ComponentLibraryGroupViewModel group)
    {
        _openFolder = group;
        FolderTitle.Text = group.Name;
        FolderItemsControl.ItemsSource = group.Items;
        FolderManageButton.IsVisible = group.IsCustom;
        FolderContentHost.IsVisible = true;
    }

    private async Task RenameFolderAsync(ComponentLibraryGroupViewModel group)
    {
        try
        {
            ContentDialog dialog = new()
            {
                Title = "重命名文件夹",
                Content = new TextBox { Text = group.Name, Watermark = "文件夹名称" },
                PrimaryButtonText = "保存",
                CloseButtonText = "取消",
                DefaultButton = ContentDialogButton.Primary
            };
            if (await dialog.ShowAsync() == ContentDialogResult.Primary &&
                dialog.Content is TextBox box && ViewModel != null)
            {
                group.EditName = box.Text ?? "";
                ViewModel.CommitRename(group);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[IslandKit] 重命名文件夹失败：{ex.Message}");
        }
    }

    private void ShowFolderMenu(ComponentLibraryGroupViewModel group, Control target)
    {
        MenuFlyout flyout = new();
        if (group.IsCustom)
        {
            MenuItem rename = new() { Header = "重命名" };
            rename.Click += (_, _) => _ = RenameFolderAsync(group);
            flyout.Items.Add(rename);

            MenuItem delete = new() { Header = "删除文件夹" };
            delete.Click += (_, _) =>
            {
                ViewModel?.RemoveFolder(group);
                FolderContentHost.IsVisible = false;
            };
            flyout.Items.Add(delete);
        }
        else
        {
            flyout.Items.Add(new MenuItem { Header = group.SummaryText, IsEnabled = false });
        }

        flyout.ShowAt(target);
    }

    private void ItemRow_ContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (sender is Control { DataContext: ComponentLibraryItemViewModel item } row)
        {
            ShowItemMenu(item, row);
            e.Handled = true;
        }
    }

    private void ShowItemMenu(ComponentLibraryItemViewModel item, Control target)
    {
        MenuFlyout flyout = new();
        MenuItem folderRoot = new() { Header = "归类到文件夹" };
        foreach (ComponentFolderOption option in item.FolderOptions)
        {
            MenuItem optionItem = new()
            {
                Header = option.Name,
                ToggleType = MenuItemToggleType.Radio,
                IsChecked = string.Equals(item.SelectedFolder.Id, option.Id, StringComparison.Ordinal)
            };
            ComponentFolderOption captured = option;
            optionItem.Click += (_, _) =>
            {
                item.SelectedFolder = captured;
                ViewModel?.AssignFolder(item, captured);
            };
            folderRoot.Items.Add(optionItem);
        }

        flyout.Items.Add(folderRoot);
        if (item.ShowAddButton)
        {
            MenuItem add = new() { Header = "添加到当前列表" };
            add.Click += (_, _) => ViewModel?.AddComponent(item);
            flyout.Items.Add(add);
        }

        flyout.ShowAt(target);
    }
}
