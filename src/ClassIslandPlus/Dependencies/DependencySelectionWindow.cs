using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using ClassIslandPlus.Core.Dependencies;
using FluentAvalonia.UI.Controls;

namespace ClassIslandPlus.Dependencies;

/// <summary>
/// 依赖选择窗口：列出主插件的所有依赖（含嵌套依赖），让用户勾选要下载的项。
/// 必选未安装依赖默认勾选，可选依赖默认不勾选，已安装依赖不显示勾选且不重复下载。
/// </summary>
public sealed class DependencySelectionWindow
{
    private readonly DependencySelectionViewModel _viewModel;
    private readonly Action<string> _onOpenDetails;
    private ContentDialog? _dialog;
    private bool _navigatedToDetails;

    private DependencySelectionWindow(
        IReadOnlyList<DependencySelectionItem> items,
        string rootId,
        Action<string> onOpenDetails)
    {
        _onOpenDetails = onOpenDetails;
        _viewModel = new DependencySelectionViewModel(items, rootId, OpenDetails);
    }

    /// <summary>显示窗口并等待用户确认；返回是否点击了「安装」以及用户勾选的依赖 ID。</summary>
    public static async Task<(bool Confirmed, IReadOnlySet<string> SelectedIds)> ShowAsync(
        IReadOnlyList<DependencySelectionItem> items,
        string rootId,
        Action<string>? onOpenDetails = null)
    {
        DependencySelectionWindow window = new(items, rootId, onOpenDetails ?? (_ => { }));
        return await window.ShowCoreAsync();
    }

    private async Task<(bool Confirmed, IReadOnlySet<string> SelectedIds)> ShowCoreAsync()
    {
        ContentDialog dialog = new()
        {
            Title = "选择要安装的依赖插件",
            Content = BuildContent(),
            PrimaryButtonText = "安装",
            CloseButtonText = "取消",
            DefaultButton = ContentDialogButton.Primary
        };
        _dialog = dialog;

        try
        {
            ContentDialogResult result = await dialog.ShowAsync();
            bool confirmed = result == ContentDialogResult.Primary && !_navigatedToDetails;
            HashSet<string> selected = new(StringComparer.Ordinal);
            foreach (DependencySelectionRow row in _viewModel.Rows)
            {
                if (row.IsSelected)
                {
                    selected.Add(row.Id);
                }
            }

            // 点击「详情」会关闭本窗口并跳转到详情页，此时不应继续安装。
            return (confirmed, selected);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[ClassIsland+] 显示依赖选择窗口失败：{ex.Message}");
            return (false, new HashSet<string>(StringComparer.Ordinal));
        }
    }

    private Control BuildContent()
    {
        StackPanel root = new() { Spacing = 10, MinWidth = 480, MaxWidth = 620 };

        root.Children.Add(new TextBlock
        {
            Text = $"安装「{_viewModel.RootId}」前，请选择要同时下载的依赖插件。" +
                   "已安装的依赖不会重复下载，也不会出现在下载勾选里。",
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            Opacity = 0.85
        });

        if (_viewModel.HasUnresolvable)
        {
            root.Children.Add(new InfoBar
            {
                IsOpen = true,
                Severity = InfoBarSeverity.Warning,
                Title = "部分依赖无法自动下载",
                Message = "有依赖在当前插件市场中找不到，可能需要手动安装；主插件仍可继续安装，但可能无法正常使用。"
            });
        }

        ScrollViewer scroll = new() { MaxHeight = 360 };
        StackPanel list = new() { Spacing = 4 };
        foreach (DependencySelectionRow row in _viewModel.Rows)
        {
            Border border = new()
            {
                Padding = new Avalonia.Thickness(10, 8),
                CornerRadius = new Avalonia.CornerRadius(6),
                DataContext = row
            };

            Grid grid = new()
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
                ColumnSpacing = 10
            };

            CheckBox checkBox = new()
            {
                IsChecked = row.IsSelected,
                IsEnabled = !row.IsDisabled,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
            };
            checkBox.IsCheckedChanged += (_, _) => row.IsSelected = checkBox.IsChecked == true;
            Grid.SetColumn(checkBox, 0);
            grid.Children.Add(checkBox);

            StackPanel texts = new() { Spacing = 2, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
            texts.Children.Add(new TextBlock
            {
                Text = row.Name,
                FontWeight = Avalonia.Media.FontWeight.Medium,
                TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis
            });
            StackPanel meta = new() { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8 };
            foreach (string text in new[] { row.Id, row.Version, row.KindText, row.DepthText })
            {
                if (!string.IsNullOrWhiteSpace(text))
                {
                    meta.Children.Add(new TextBlock { Text = text, FontSize = 12, Opacity = 0.7 });
                }
            }
            texts.Children.Add(meta);
            texts.Children.Add(new TextBlock { Text = row.HintText, FontSize = 12, Opacity = 0.65 });
            Grid.SetColumn(texts, 1);
            grid.Children.Add(texts);

            Button details = new()
            {
                Content = "详情",
                Padding = new Avalonia.Thickness(10, 4),
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                Tag = row
            };
            details.Click += DetailsButton_OnClick;
            Grid.SetColumn(details, 2);
            grid.Children.Add(details);

            border.Child = grid;
            list.Children.Add(border);
        }

        scroll.Content = list;
        root.Children.Add(scroll);
        root.Children.Add(new TextBlock
        {
            Text = "提示：点击「详情」可以切换到该插件的正常详情页；取消勾选必选依赖仍可继续，但会弹出可能无法使用的警告。",
            FontSize = 12,
            Opacity = 0.65,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap
        });
        return root;
    }

    private void DetailsButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: DependencySelectionRow row })
        {
            OpenDetails(row.Id);
        }
    }

    private void OpenDetails(string id)
    {
        // 先关闭选择窗口，再切换到插件详情页，避免弹层叠加。
        _navigatedToDetails = true;
        ContentDialog? dialog = _dialog;
        Dispatcher.UIThread.Post(() =>
        {
            try { dialog?.Hide(); }
            catch { /* 窗口已关闭时忽略 */ }
            _onOpenDetails(id);
        }, DispatcherPriority.Background);
    }
}
