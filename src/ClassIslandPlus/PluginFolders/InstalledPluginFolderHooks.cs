using System.Reflection;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ClassIsland.Core.Models.Plugin;
using ClassIsland.Shared;
using ClassIslandPlus.Core.PluginFolders;
using FluentAvalonia.UI.Controls;
using HarmonyLib;

namespace ClassIslandPlus.PluginFolders;

/// <summary>
/// 把「已安装插件文件夹」接入 ClassIsland 的插件设置页，分两部分：
/// 1) 用 Harmony 前缀给 ViewModel 的私有 <c>PluginSourceFilter</c> 加上文件夹条件，
///    让原生 DynamicData 过滤链自己完成筛选，不破坏 ItemsSource 绑定；
/// 2) 在「已安装」页签的搜索栏区域插入一条文件夹工具条（选择/新建/重命名/删除/归类），
///    并随页签切换显示/隐藏。
///
/// 不修改 ClassIsland 的任何文件与 ViewModel；找不到关键 API 时降级为不生效。
/// </summary>
public static class InstalledPluginFolderHooks
{
    private const string LogPrefix = "[IslandKit] ";
    private const string PageTypeName = "ClassIsland.Views.SettingPages.PluginsSettingsPage";
    private const string ViewModelTypeName = "ClassIsland.ViewModels.SettingsPages.PluginsSettingsPageViewModel";

    private static readonly ConditionalWeakTable<object, PageState> States = new();
    private static bool _installed;
    private static InstalledPluginFolderService? _service;

    /// <summary>当前选择的文件夹 ID；空字符串表示全部，<see cref="InstalledPluginFolderOrganizer.UncategorizedKey"/> 表示未分类。</summary>
    private static string _selectedFolderId = "";

    private sealed class PageState
    {
        public ComboBox? Combo { get; set; }
        public Control? Bar { get; set; }
        public bool Updating { get; set; }
    }

    /// <summary>安装补丁。重复调用安全。</summary>
    public static void Install(InstalledPluginFolderService service)
    {
        _service = service;
        if (_installed)
        {
            return;
        }

        try
        {
            Type? vmType = AccessTools.TypeByName(ViewModelTypeName);
            MethodInfo? filter = vmType == null
                ? null
                : AccessTools.Method(vmType, "PluginSourceFilter");
            if (filter != null)
            {
                new Harmony("classislandplus.pluginfolders.filter").Patch(
                    filter,
                    prefix: new HarmonyMethod(typeof(InstalledPluginFolderHooks), nameof(FilterPrefix)));
            }
            else
            {
                Log("找不到插件列表过滤方法，已跳过按文件夹筛选。");
            }

            Type? pageType = AccessTools.TypeByName(PageTypeName);
            ConstructorInfo? ctor = pageType == null ? null : AccessTools.Constructor(pageType);
            if (ctor != null)
            {
                new Harmony("classislandplus.pluginfolders.page").Patch(
                    ctor,
                    postfix: new HarmonyMethod(typeof(InstalledPluginFolderHooks), nameof(PageConstructorPostfix)));
            }
            else
            {
                Log("找不到插件设置页类型，已跳过文件夹筛选条。");
            }

            _installed = true;
        }
        catch (Exception ex)
        {
            Log($"接入已安装插件文件夹失败：{ex.Message}");
        }
    }

    /// <summary>
    /// 前缀补丁：文件夹条件与原生条件取「与」。
    /// 原生方法返回 false 时保持 false；返回 true 时再判断该插件是否属于当前文件夹。
    /// </summary>
    private static bool FilterPrefix(KeyValuePair<string, PluginInfo> kvp, object __instance, ref bool __result)
    {
        InstalledPluginFolderService? service = _service ?? IAppHost.TryGetService<InstalledPluginFolderService>();
        if (service == null || string.IsNullOrEmpty(_selectedFolderId))
        {
            return true;
        }

        try
        {
            object? vm = __instance;
            string keyword = vm.GetType().GetProperty("PluginFilterText")?.GetValue(vm) as string ?? "";
            IReadOnlySet<string> visible = service.FilterPluginIds(keyword, _selectedFolderId);
            if (!visible.Contains(kvp.Key))
            {
                __result = false;
                return false;
            }
        }
        catch (Exception ex)
        {
            Log($"应用文件夹筛选失败：{ex.Message}");
        }

        return true;
    }

    private static void PageConstructorPostfix(object __instance)
    {
        try
        {
            if (__instance is not Control page)
            {
                return;
            }

            InstalledPluginFolderService? service = _service ?? IAppHost.TryGetService<InstalledPluginFolderService>();
            if (service == null)
            {
                return;
            }

            Dispatcher.UIThread.Post(() => Attach(page, service), DispatcherPriority.Background);
        }
        catch (Exception ex)
        {
            Log($"增强插件设置页失败：{ex.Message}");
        }
    }

    private static void Attach(Control page, InstalledPluginFolderService service)
    {
        try
        {
            // 左侧容器：Grid（2 行），第 0 行是含搜索框/TabStrip/刷新按钮的 StackPanel。
            // 同时沿可视树与逻辑树查找，避免页面尚未附加到可视树时找不到控件。
            IEnumerable<Control> descendants = page.GetVisualDescendants().OfType<Control>()
                .Concat(page.GetLogicalDescendants().OfType<Control>())
                .Distinct();
            ListBox? list = descendants.OfType<ListBox>()
                .FirstOrDefault(x => x.ItemsSource != null || x.Name == null);
            Grid? host = list?.Parent as Grid;
            StackPanel? header = host?.Children.OfType<StackPanel>().FirstOrDefault();
            if (header == null || host == null)
            {
                Log($"找不到插件页的搜索栏容器（list={list != null}, host={host != null}, header={header != null}），已跳过文件夹工具条。");
                return;
            }

            Log("已找到插件页左侧容器，正在插入文件夹工具条。");

            PageState state = States.GetValue(page, _ => new PageState());
            Grid bar = new()
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto,Auto,Auto"),
                Margin = new Avalonia.Thickness(0, 4, 0, 0)
            };

            ComboBox combo = new()
            {
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
                MaxDropDownHeight = 320,
                Margin = new Avalonia.Thickness(0, 0, 4, 0)
            };
            combo.SelectionChanged += (_, _) => OnFolderChanged(combo, state, page);
            Grid.SetColumn(combo, 0);
            bar.Children.Add(combo);
            state.Combo = combo;

            AddBarButton(bar, 1, "\ue710", "新建文件夹", () => _ = NewFolderAsync(service));
            AddBarButton(bar, 2, "\ue8ac", "重命名文件夹", () => _ = RenameFolderAsync(service));
            AddBarButton(bar, 3, "\ue74d", "删除文件夹", () => _ = DeleteFolderAsync(service));
            AddBarButton(bar, 4, "\ue8b7", "把选中插件归类到文件夹",
                () => _ = AssignSelectedAsync(page, service));

            header.Children.Add(bar);
            state.Bar = bar;

            service.Store.Changed += (_, _) => Dispatcher.UIThread.Post(
                () => RefreshCombo(combo, state, service), DispatcherPriority.Background);
            RefreshCombo(combo, state, service);

            bar.IsVisible = GetCategoryIndex(page) == 1;
            SubscribeCategoryChanges(page, bar);
        }
        catch (Exception ex)
        {
            Log($"添加文件夹工具条失败：{ex.Message}");
        }
    }

    private static void AddBarButton(Grid bar, int column, string glyph, string tip, Action onClick)
    {
        Button button = new()
        {
            Content = new ClassIsland.Core.Controls.FluentIcon(glyph),
            Padding = new Avalonia.Thickness(7, 4),
            Margin = new Avalonia.Thickness(2, 0, 0, 0),
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Stretch
        };
        ToolTip.SetTip(button, tip);
        button.Click += (_, _) => onClick();
        Grid.SetColumn(button, column);
        bar.Children.Add(button);
    }

    /// <summary>当前选中的文件夹 ID；空字符串表示「全部分类」。</summary>
    private static string CurrentFolder()
    {
        return _selectedFolderId;
    }

    private static async Task NewFolderAsync(InstalledPluginFolderService service)
    {
        try
        {
            ContentDialog dialog = new()
            {
                Title = "新建文件夹",
                Content = new TextBox { Watermark = "文件夹名称" },
                PrimaryButtonText = "新建",
                CloseButtonText = "取消",
                DefaultButton = ContentDialogButton.Primary
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary ||
                dialog.Content is not TextBox box || string.IsNullOrWhiteSpace(box.Text))
            {
                return;
            }

            string id = service.Store.AddFolder(box.Text.Trim());
            if (!string.IsNullOrEmpty(id))
            {
                _selectedFolderId = id;
                Log($"已新建插件文件夹「{box.Text.Trim()}」。");
            }
        }
        catch (Exception ex)
        {
            Log($"新建文件夹失败：{ex.Message}");
        }
    }

    private static async Task RenameFolderAsync(InstalledPluginFolderService service)
    {
        string id = CurrentFolder();
        if (string.IsNullOrEmpty(id) ||
            string.Equals(id, InstalledPluginFolderOrganizer.UncategorizedKey, StringComparison.Ordinal))
        {
            await ShowTipAsync("请先选择一个自定义文件夹");
            return;
        }

        try
        {
            string? current = service.Store.Folders
                .FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.Ordinal))?.Name;
            if (current == null)
            {
                return;
            }

            ContentDialog dialog = new()
            {
                Title = "重命名文件夹",
                Content = new TextBox { Text = current, Watermark = "文件夹名称" },
                PrimaryButtonText = "保存",
                CloseButtonText = "取消",
                DefaultButton = ContentDialogButton.Primary
            };
            if (await dialog.ShowAsync() == ContentDialogResult.Primary &&
                dialog.Content is TextBox box && !string.IsNullOrWhiteSpace(box.Text))
            {
                service.Store.RenameFolder(id, box.Text.Trim());
            }
        }
        catch (Exception ex)
        {
            Log($"重命名文件夹失败：{ex.Message}");
        }
    }

    private static async Task DeleteFolderAsync(InstalledPluginFolderService service)
    {
        string id = CurrentFolder();
        if (string.IsNullOrEmpty(id) ||
            string.Equals(id, InstalledPluginFolderOrganizer.UncategorizedKey, StringComparison.Ordinal))
        {
            await ShowTipAsync("请先选择一个自定义文件夹");
            return;
        }

        try
        {
            string? name = service.Store.Folders
                .FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.Ordinal))?.Name ?? "";
            bool ok = await ClassIsland.Core.Helpers.UI.ContentDialogHelper.ShowConfirmationDialog(
                "删除文件夹",
                $"确定要删除文件夹「{name}」吗？其中的插件不会被卸载，只会恢复为「未分类」。",
                positiveText: "删除",
                negativeText: "取消");
            if (ok)
            {
                service.Store.RemoveFolder(id);
                _selectedFolderId = "";
                Log($"已删除插件文件夹「{name}」。");
            }
        }
        catch (Exception ex)
        {
            Log($"删除文件夹失败：{ex.Message}");
        }
    }

    /// <summary>把插件页当前选中的插件归入当前文件夹。</summary>
    private static async Task AssignSelectedAsync(Control page, InstalledPluginFolderService service)
    {
        try
        {
            string target = CurrentFolder();
            if (string.IsNullOrEmpty(target))
            {
                await ShowTipAsync("请先在下拉框中选择一个文件夹");
                return;
            }

            object? vm = page.GetType().GetProperty("ViewModel")?.GetValue(page);
            object? selected = vm?.GetType().GetProperty("SelectedPluginInfo")?.GetValue(vm);
            string? pluginId = selected is PluginInfo info
                ? info.Manifest?.Id
                : selected?.GetType().GetProperty("Manifest")?.GetValue(selected) is PluginManifest manifest
                    ? manifest.Id
                    : null;
            if (string.IsNullOrWhiteSpace(pluginId))
            {
                await ShowTipAsync("请先在左侧列表选中一个已安装的插件");
                return;
            }

            string folderId = string.Equals(target, InstalledPluginFolderOrganizer.UncategorizedKey,
                StringComparison.Ordinal)
                ? ""
                : target;
            service.Store.Assign(pluginId, folderId);
            Log($"已把插件 {pluginId} 归入{(folderId.Length == 0 ? "未分类" : "所选文件夹")}。");
        }
        catch (Exception ex)
        {
            Log($"归类插件失败：{ex.Message}");
        }
    }

    private static async Task ShowTipAsync(string message)
    {
        try
        {
            await new ContentDialog
            {
                Title = "提示",
                Content = new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                CloseButtonText = "知道了"
            }.ShowAsync();
        }
        catch (Exception ex)
        {
            Log($"显示提示失败：{ex.Message}");
        }
    }

    private static int GetCategoryIndex(Control page)
    {
        try
        {
            object? vm = page.GetType().GetProperty("ViewModel")?.GetValue(page);
            return vm?.GetType().GetProperty("PluginCategoryIndex")?.GetValue(vm) is int index ? index : 0;
        }
        catch
        {
            return 0;
        }
    }

    private static void SubscribeCategoryChanges(Control page, Control bar)
    {
        try
        {
            object? vm = page.GetType().GetProperty("ViewModel")?.GetValue(page);
            if (vm is not System.ComponentModel.INotifyPropertyChanged changed)
            {
                return;
            }

            changed.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == "PluginCategoryIndex")
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        bar.IsVisible = GetCategoryIndex(page) == 1;
                        if (!bar.IsVisible && !string.IsNullOrEmpty(_selectedFolderId))
                        {
                            // 离开「已安装」页签时清除筛选，避免在市场页误过滤。
                            _selectedFolderId = "";
                            RefreshViewModels(page);
                        }
                    });
                }
            };
        }
        catch
        {
            // 监听失败时工具条仍可用，只是不会随页签自动隐藏。
        }
    }

    private static void RefreshCombo(ComboBox combo, PageState state, InstalledPluginFolderService service)
    {
        state.Updating = true;
        try
        {
            string current = _selectedFolderId;
            List<FolderChoice> choices =
            [
                new("", "全部分类"),
                new(InstalledPluginFolderOrganizer.UncategorizedKey, "未分类"),
                .. service.Store.Folders.Select(x => new FolderChoice(x.Id, x.Name))
            ];
            combo.ItemsSource = choices;
            combo.DisplayMemberBinding = new Binding("Name");
            combo.SelectedItem = choices.FirstOrDefault(x => string.Equals(x.Id, current, StringComparison.Ordinal))
                                 ?? choices[0];
        }
        catch (Exception ex)
        {
            Log($"刷新文件夹筛选条失败：{ex.Message}");
        }
        finally
        {
            state.Updating = false;
        }
    }

    private static void OnFolderChanged(ComboBox combo, PageState state, Control page)
    {
        if (state.Updating || combo.SelectedItem is not FolderChoice choice)
        {
            return;
        }

        string previous = _selectedFolderId;
        _selectedFolderId = choice.Id;
        if (string.Equals(previous, choice.Id, StringComparison.Ordinal))
        {
            return;
        }

        RefreshViewModels(page);
    }

    /// <summary>
    /// 触发原生过滤链重新求值：DynamicData 的 Filter 由 PluginFilterText / PluginCategoryIndex
    /// 的变更驱动，因此短暂改写一次搜索文本即可让文件夹条件生效。
    /// </summary>
    private static void RefreshViewModels(Control? page = null)
    {
        try
        {
            if (page == null)
            {
                return;
            }

            object? vm = page.GetType().GetProperty("ViewModel")?.GetValue(page);
            PropertyInfo? prop = vm?.GetType().GetProperty("PluginFilterText");
            if (vm == null || prop == null)
            {
                return;
            }

            string current = prop.GetValue(vm) as string ?? "";
            prop.SetValue(vm, current + " ");
            prop.SetValue(vm, current);
        }
        catch (Exception ex)
        {
            Log($"刷新插件列表失败：{ex.Message}");
        }
    }

    private static void Log(string message)
    {
        Console.WriteLine(LogPrefix + message);
        try
        {
            string path = Path.Combine(
                ClassIsland.Core.CommonDirectories.AppConfigPath, "Plugins", "classislandplus", "PluginFolders.log");
            string? folder = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(folder);
            }

            File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
        }
        catch
        {
            // 日志写入失败不影响功能。
        }
    }
}

/// <summary>文件夹下拉的一个选项。</summary>
public sealed record FolderChoice(string Id, string Name);
