using Avalonia.Controls;
using Avalonia.Interactivity;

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
    public void SetAddAction(Action<ClassIsland.Core.Attributes.ComponentInfo>? addAction)
    {
        ViewModel?.SetAddAction(addAction);
    }

    private void AddFolderButton_OnClick(object? sender, RoutedEventArgs e)
    {
        ViewModel?.AddFolder();
    }

    private void ReloadButton_OnClick(object? sender, RoutedEventArgs e)
    {
        ViewModel?.Reload();
    }

    private void RenameFolderButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: ComponentLibraryGroupViewModel group })
        {
            ViewModel?.CommitRename(group);
        }
    }

    private void DeleteFolderButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: ComponentLibraryGroupViewModel group })
        {
            ViewModel?.RemoveFolder(group);
        }
    }

    private void ItemAddButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: ComponentLibraryItemViewModel item })
        {
            ViewModel?.AddComponent(item);
        }
    }
}
