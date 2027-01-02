using System.Reflection;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ClassIsland.Shared;
using HarmonyLib;

namespace ClassIslandPlus.PluginFolders;

/// <summary>
/// 把「已安装插件文件夹」界面接入 ClassIsland 的插件设置页：
/// 在「已安装」页签的搜索栏区域插入一个文件夹图标格子视图，随页签切换显示/隐藏。
/// 视图内直接提供新建/重命名/删除文件夹与插件归类，无需先选择文件夹和插件。
///
/// 只通过 Harmony 构造后补丁与可视树操作完成，不修改 ClassIsland 的任何文件与 ViewModel；
/// 找不到关键控件时降级为不生效。开关关闭时不插入视图。
/// </summary>
public static class InstalledPluginFolderHooks
{
    private const string LogPrefix = "[IslandKit] ";
    private const string PageTypeName = "ClassIsland.Views.SettingPages.PluginsSettingsPage";

    private static readonly ConditionalWeakTable<object, PageState> States = new();
    private static bool _installed;
    private static InstalledPluginFolderService? _service;

    private sealed class PageState
    {
        public Control? View { get; set; }
        public Control? Host { get; set; }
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
            Type? pageType = AccessTools.TypeByName(PageTypeName);
            ConstructorInfo? ctor = pageType == null ? null : AccessTools.Constructor(pageType);
            if (ctor == null)
            {
                Log("找不到插件设置页类型，已跳过已安装插件文件夹增强。");
                return;
            }

            new Harmony("classislandplus.pluginfolders.page").Patch(
                ctor,
                postfix: new HarmonyMethod(typeof(InstalledPluginFolderHooks), nameof(PageConstructorPostfix)));
            _installed = true;
        }
        catch (Exception ex)
        {
            Log($"接入已安装插件文件夹失败：{ex.Message}");
        }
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
            if (!service.Store.Enabled)
            {
                Log("已安装插件文件夹增强已关闭。");
                return;
            }

            // 左侧容器 Grid（2 行）：第 0 行是搜索栏 StackPanel，第 1 行是插件列表。
            ListBox? list = page.GetVisualDescendants().OfType<ListBox>()
                .FirstOrDefault(x => x.ItemsSource != null || x.Name == null);
            Grid? host = list?.Parent as Grid;
            StackPanel? header = host?.Children.OfType<StackPanel>().FirstOrDefault();
            if (header == null || host == null)
            {
                Log("找不到插件页的搜索栏容器，已跳过文件夹视图。");
                return;
            }

            PageState state = States.GetValue(page, _ => new PageState());
            InstalledPluginFoldersView view = new();
            view.Attach(service);
            header.Children.Add(view);
            state.View = view;
            state.Host = host;

            view.IsVisible = GetCategoryIndex(page) == 1;
            SubscribeCategoryChanges(page, view);
            service.Store.Changed += (_, _) => Dispatcher.UIThread.Post(() =>
                view.IsVisible = service.Store.Enabled && GetCategoryIndex(page) == 1);

            Log("已插入已安装插件文件夹视图。");
        }
        catch (Exception ex)
        {
            Log($"添加文件夹视图失败：{ex.Message}");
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

    private static void SubscribeCategoryChanges(Control page, Control view)
    {
        try
        {
            object? vm = page.GetType().GetProperty("ViewModel")?.GetValue(page);
            if (vm is not System.ComponentModel.INotifyPropertyChanged changed)
            {
                return;
            }

            InstalledPluginFolderService? service = _service ?? IAppHost.TryGetService<InstalledPluginFolderService>();
            changed.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == "PluginCategoryIndex")
                {
                    Dispatcher.UIThread.Post(() =>
                        view.IsVisible = (service?.Store.Enabled ?? true) && GetCategoryIndex(page) == 1);
                }
            };
        }
        catch
        {
            // 监听失败时视图仍可用，只是不会随页签自动切换。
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
