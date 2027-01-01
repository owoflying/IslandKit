using System.Reflection;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Models.Plugin;
using ClassIsland.Shared;
using HarmonyLib;
using Microsoft.Extensions.Logging;

namespace ClassIslandPlus.Dependencies;

/// <summary>
/// 把依赖选择窗口接入 ClassIsland 自带的插件市场安装流程。
/// 用 Harmony 前缀拦截 <c>PluginsSettingsPage.InstallPlugin(string)</c>：
/// 因为拦截的是安装命令本身，所以无论是否启用了我们替换过的插件市场，都能生效。
/// </summary>
public static class DependencyInstallHooks
{
    private const string LogPrefix = "[ClassIsland+] ";
    private const string PluginsPageTypeName = "ClassIsland.Views.SettingPages.PluginsSettingsPage";
    private static bool _installed;
    private static DependencyInstallService? _service;

    /// <summary>安装补丁。重复调用安全。</summary>
    public static void Install(DependencyInstallService service)
    {
        _service = service;
        if (_installed)
        {
            return;
        }

        try
        {
            Type? pageType = AccessTools.TypeByName(PluginsPageTypeName);
            MethodInfo? install = pageType == null
                ? null
                : AccessTools.Method(pageType, "InstallPlugin", [typeof(string)]);
            if (install == null)
            {
                Log("找不到内置插件市场的安装方法，依赖选择窗口不会启用。");
                return;
            }

            new Harmony("classislandplus.dependencies.install").Patch(
                install,
                prefix: new HarmonyMethod(typeof(DependencyInstallHooks), nameof(InstallPrefix)));
            _installed = true;
            Log("已接入内置插件市场的依赖选择窗口。");
        }
        catch (Exception ex)
        {
            Log($"接入依赖选择窗口失败：{ex.Message}");
        }
    }

    /// <summary>
    /// 同步判断是否存在依赖：没有依赖时直接交回 ClassIsland 原生安装流程（不干扰它的
    /// 系统兼容性检查等逻辑）；有依赖时接管并异步显示选择窗口。
    /// </summary>
    /// <param name="__instance">ClassIsland 插件设置页实例。</param>
    /// <param name="id">要安装的插件 ID。</param>
    /// <param name="__result">
    /// 原方法是 <c>async Task</c>；Harmony 跳过原方法时必须给出非 null 的 Task，
    /// 否则 AsyncRelayCommand 会调用 AwaitAndThrowIfFailed(null) 抛出 NullReferenceException。
    /// </param>
    private static bool InstallPrefix(object __instance, string id, ref Task __result)
    {
        DependencyInstallService? service = _service;
        if (service == null || string.IsNullOrWhiteSpace(id))
        {
            return true;
        }

        bool hasDependencies;
        try
        {
            hasDependencies = service.HasDependencies(id);
        }
        catch (Exception ex)
        {
            Log($"检查依赖失败，交回原生安装流程：{ex.Message}");
            return true;
        }

        if (!hasDependencies)
        {
            return true;
        }

        // 显示选择窗口并完成安装；用 __result 返回非 null 的 Task 给调用方，保持命令语义。
        __result = HandleAsync(service, id) ?? Task.CompletedTask;
        return false;
    }

    private static async Task HandleAsync(DependencyInstallService service, string id)
    {
        try
        {
            await service.HandleInstallRequestAsync(id);
        }
        catch (Exception ex)
        {
            Log($"处理依赖安装失败：{ex.Message}");
        }
    }

    /// <summary>在插件详情页中选中指定插件，实现「点击依赖查看详情」。</summary>
    public static void OpenPluginDetails(string id)
    {
        try
        {
            IUriNavigationService? navigation = IAppHost.TryGetService<IUriNavigationService>();
            navigation?.NavigateWrapped(new Uri("classisland://app/settings/classisland.plugins"));

            Dispatcher.UIThread.Post(() => SelectPlugin(id), DispatcherPriority.Background);
        }
        catch (Exception ex)
        {
            Log($"打开插件详情页失败：{ex.Message}");
        }
    }

    private static void SelectPlugin(string id)
    {
        try
        {
            IPluginMarketService? market = IAppHost.TryGetService<IPluginMarketService>();
            if (market == null || !market.MergedPlugins.TryGetValue(id, out PluginInfo? info) || info == null)
            {
                return;
            }

            // 找到当前打开的插件设置页，设置它的 ViewModel.SelectedPluginInfo。
            foreach (Avalonia.Controls.Window window in GetWindows())
            {
                foreach (Control control in window.GetVisualDescendants().OfType<Control>())
                {
                    if (control.GetType().FullName != PluginsPageTypeName)
                    {
                        continue;
                    }

                    object? vm = control.GetType().GetProperty("ViewModel")?.GetValue(control);
                    vm?.GetType().GetProperty("SelectedPluginInfo")?.SetValue(vm, info);
                    vm?.GetType().GetProperty("PluginCategoryIndex")?.SetValue(vm, 0);
                    return;
                }
            }
        }
        catch (Exception ex)
        {
            Log($"定位插件详情页失败：{ex.Message}");
        }
    }

    private static IEnumerable<Avalonia.Controls.Window> GetWindows()
    {
        Avalonia.Application? app = Avalonia.Application.Current;
        if (app?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
        {
            return desktop.Windows.ToArray();
        }

        return [];
    }

    private static void Log(string message)
    {
        Console.WriteLine(LogPrefix + message);
        try
        {
            string? folder = ClassIsland.Core.CommonDirectories.AppConfigPath is string p
                ? System.IO.Path.Combine(p, "Plugins", "classislandplus")
                : null;
            if (folder != null)
            {
                System.IO.Directory.CreateDirectory(folder);
                System.IO.File.AppendAllText(System.IO.Path.Combine(folder, "Dependencies.log"),
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
            }
        }
        catch
        {
            // 日志写入失败不影响功能。
        }
    }
}
