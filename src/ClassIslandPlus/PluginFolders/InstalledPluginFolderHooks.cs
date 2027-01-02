using System.Reflection;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ClassIsland.Core.Models.Plugin;
using ClassIsland.Shared;
using ClassIslandPlus.Core.PluginFolders;
using HarmonyLib;

namespace ClassIslandPlus.PluginFolders;

/// <summary>
/// 把「已安装插件文件夹」接入 ClassIsland 的插件设置页，分两部分：
/// 1) 用 Harmony 前缀给 ViewModel 的私有 <c>PluginSourceFilter</c> 加上文件夹条件，
///    让原生 DynamicData 过滤链自己完成筛选，不破坏 ItemsSource 绑定；
/// 2) 在「已安装」页签的搜索栏区域插入一个文件夹选择下拉，并随页签切换显示/隐藏。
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
            ListBox? list = page.GetVisualDescendants().OfType<ListBox>()
                .FirstOrDefault(x => x.Name == null || x.ItemsSource != null);
            Grid? host = list?.Parent as Grid;
            StackPanel? header = host?.Children.OfType<StackPanel>().FirstOrDefault();
            if (header == null || host == null)
            {
                Log("找不到插件页的搜索栏容器，已跳过文件夹筛选条。");
                return;
            }

            PageState state = States.GetValue(page, _ => new PageState());
            ComboBox combo = new()
            {
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
                Margin = new Avalonia.Thickness(0, 4, 0, 0),
                MaxDropDownHeight = 320
            };
            combo.SelectionChanged += (_, _) => OnFolderChanged(combo, state, page);
            header.Children.Add(combo);
            state.Combo = combo;

            service.Store.Changed += (_, _) => Dispatcher.UIThread.Post(
                () => RefreshCombo(combo, state, service), DispatcherPriority.Background);
            RefreshCombo(combo, state, service);

            combo.IsVisible = GetCategoryIndex(page) == 1;
            SubscribeCategoryChanges(page, combo);
        }
        catch (Exception ex)
        {
            Log($"添加文件夹筛选条失败：{ex.Message}");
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

    private static void SubscribeCategoryChanges(Control page, ComboBox combo)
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
                        combo.IsVisible = GetCategoryIndex(page) == 1;
                        if (!combo.IsVisible && !string.IsNullOrEmpty(_selectedFolderId))
                        {
                            // 离开「已安装」页签时清除筛选，避免在市场页误过滤。
                            _selectedFolderId = "";
                            RefreshViewModels();
                        }
                    });
                }
            };
        }
        catch
        {
            // 监听失败时筛选条仍可用，只是不会随页签自动隐藏。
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
    }
}

/// <summary>文件夹下拉的一个选项。</summary>
public sealed record FolderChoice(string Id, string Name);
