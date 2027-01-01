using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using ClassIsland.Core.Attributes;

namespace ClassIslandPlus.ComponentLibrary;

/// <summary>
/// 共享的组件库界面：搜索、按来源插件筛选、自定义文件夹与归类。
/// 用于编辑模式的“组件库”抽屉和设置页的“组件库”页签。
/// </summary>
public partial class ComponentLibraryView : UserControl
{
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

    private void AddFolderButton_OnClick(object? sender, RoutedEventArgs e)
    {
        ViewModel?.AddFolder();
    }

    private void NewFolderBox_OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && ViewModel != null && ViewModel.AddFolder())
        {
            e.Handled = true;
        }
    }

    private void RenameBox_OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not Control { DataContext: ComponentLibraryGroupViewModel group })
        {
            return;
        }

        if (e.Key == Key.Enter)
        {
            ViewModel?.CommitRename(group);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            ViewModel?.CancelRename(group);
            e.Handled = true;
        }
    }

    private void ReloadButton_OnClick(object? sender, RoutedEventArgs e)
    {
        ViewModel?.Reload();
    }

    private void CommitRenameButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: ComponentLibraryGroupViewModel group })
        {
            ViewModel?.CommitRename(group);
        }
    }

    private void CancelRenameButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: ComponentLibraryGroupViewModel group })
        {
            ViewModel?.CancelRename(group);
        }
    }

    private void FolderMoreButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control { DataContext: ComponentLibraryGroupViewModel group } button)
        {
            return;
        }

        MenuFlyout flyout = new();
        MenuItem rename = new() { Header = "重命名" };
        rename.Click += (_, _) => group.IsRenaming = true;
        flyout.Items.Add(rename);

        MenuItem delete = new() { Header = "删除文件夹" };
        delete.Click += (_, _) => ViewModel?.RemoveFolder(group);
        flyout.Items.Add(delete);

        flyout.ShowAt(button);
    }

    private void ItemMoreButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: ComponentLibraryItemViewModel item } control)
        {
            ShowItemMenu(item, control);
        }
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
