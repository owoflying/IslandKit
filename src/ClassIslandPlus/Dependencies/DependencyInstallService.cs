using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Reflection;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Models.Plugin;
using ClassIsland.Shared;
using ClassIslandPlus.Core.Dependencies;
using FluentAvalonia.UI.Controls;
using Microsoft.Extensions.Logging;

namespace ClassIslandPlus.Dependencies;

/// <summary>
/// 依赖安装服务：读取 ClassIsland 插件市场中的依赖信息、构建依赖图、
/// 展示选择窗口、按用户勾选触发下载，并监控下载结果。
/// 只依赖公开的插件 SDK 接口，因此替换过的市场和原生市场都能工作。
/// </summary>
public sealed class DependencyInstallService
{
    private const string LogPrefix = "[ClassIsland+] ";
    private readonly string _packageRoot;
    private ILogger? _logger;

    public DependencyInstallService(string packageRoot)
    {
        _packageRoot = packageRoot;
        try
        {
            _logger = IAppHost.Host?.Services.GetService(typeof(ILoggerFactory)) is ILoggerFactory factory
                ? factory.CreateLogger("ClassIslandPlus.Dependencies")
                : null;
        }
        catch
        {
            // 日志服务不可用时仍可工作。
        }
    }

    /// <summary>构建当前市场的依赖目录。</summary>
    public DependencyCatalog BuildCatalog()
    {
        List<DependencyCatalogEntry> entries = [];
        IPluginMarketService? market = IAppHost.TryGetService<IPluginMarketService>();

        if (market != null)
        {
            foreach (PluginIndex index in market.Indexes.Values)
            {
                foreach (PluginIndexItem item in index.Plugins)
                {
                    if (string.IsNullOrWhiteSpace(item.Manifest?.Id))
                    {
                        continue;
                    }

                    List<DependencyEdge> edges = [];
                    foreach (PluginDependency dependency in item.Manifest.Dependencies ?? [])
                    {
                        if (!string.IsNullOrWhiteSpace(dependency.Id))
                        {
                            edges.Add(new DependencyEdge(item.Manifest.Id, dependency.Id, dependency.IsRequired));
                        }
                    }

                    entries.Add(new DependencyCatalogEntry(
                        item.Manifest.Id,
                        item.Manifest.Name,
                        item.Manifest.Version,
                        edges));
                }
            }
        }

        DependencyCatalog catalog = new(entries);
        foreach (PluginInfo plugin in IPluginService.LoadedPlugins)
        {
            if (!string.IsNullOrWhiteSpace(plugin.Manifest?.Id))
            {
                catalog.InstalledIds.Add(plugin.Manifest.Id);
            }
        }

        // 已在下载队列或已有安装包的插件不再重复下载。
        if (market != null)
        {
            object? tasks = market.GetType().GetProperty("DownloadTasks")?.GetValue(market);
            if (tasks is System.Collections.IDictionary dictionary)
            {
                foreach (object key in dictionary.Keys)
                {
                    if (key is string id)
                    {
                        catalog.QueuedIds.Add(id);
                    }
                }
            }
        }

        try
        {
            if (Directory.Exists(_packageRoot))
            {
                foreach (string file in Directory.EnumerateFiles(_packageRoot, "*.cipx"))
                {
                    catalog.QueuedIds.Add(Path.GetFileNameWithoutExtension(file));
                }
            }
        }
        catch (Exception ex)
        {
            Log($"读取插件包缓存失败：{ex.Message}");
        }

        return catalog;
    }

    /// <summary>判断指定插件是否存在需要展示的依赖（含嵌套依赖）。</summary>
    public bool HasDependencies(string rootId)
    {
        if (string.IsNullOrWhiteSpace(rootId))
        {
            return false;
        }

        return DependencyGraph.Build(BuildCatalog(), rootId).Count > 0;
    }

    /// <summary>
    /// 显示依赖选择窗口并按勾选结果下载。返回是否由本插件完成了安装处理。
    /// </summary>
    public async Task<bool> HandleInstallRequestAsync(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        DependencyCatalog catalog = BuildCatalog();
        IReadOnlyList<DependencySelectionItem> items = DependencyGraph.Build(catalog, id);

        // 没有任何依赖时无需打扰用户，交回原生流程。
        if (items.Count == 0)
        {
            return false;
        }

        (bool confirmed, IReadOnlySet<string> selected) = await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(
            () => DependencySelectionWindow.ShowAsync(items, id, DependencyInstallHooks.OpenPluginDetails));
        if (!confirmed)
        {
            Log("用户取消了依赖选择窗口，安装未开始。");
            return true;
        }

        if (DependencyGraph.ShouldWarnAboutRequiredMissing(items, selected))
        {
            bool proceed = await ClassIsland.Core.Helpers.UI.ContentDialogHelper.ShowConfirmationDialog(
                "缺少必选依赖",
                "您取消勾选了至少一个必选依赖。继续安装后，主插件可能无法正常加载或使用。" +
                Environment.NewLine + Environment.NewLine + "仍要继续安装吗？",
                positiveText: "仍然继续",
                negativeText: "返回修改");
            if (!proceed)
            {
                // 再给用户一次机会回到选择窗口。
                return await HandleInstallRequestAsync(id);
            }
        }

        IReadOnlyList<string> order = DependencyGraph.ResolveDownloadOrder(items, selected, id);
        await DownloadAsync(order, items, id);
        return true;
    }

    /// <summary>按顺序触发下载，并监控结果，主插件下载成功但依赖失败时给出明确警告。</summary>
    private async Task DownloadAsync(
        IReadOnlyList<string> order,
        IReadOnlyList<DependencySelectionItem> items,
        string rootId)
    {
        IPluginMarketService? market = IAppHost.TryGetService<IPluginMarketService>();
        if (market == null)
        {
            Log("插件市场服务不可用，无法下载依赖。");
            return;
        }

        object? tasksObject = market.GetType().GetProperty("DownloadTasks")?.GetValue(market);
        System.Collections.IDictionary? tasks = tasksObject as System.Collections.IDictionary;
        INotifyCollectionChanged? notifier = tasksObject as INotifyCollectionChanged;

        HashSet<string> failed = new(StringComparer.Ordinal);
        HashSet<string> pending = new(order, StringComparer.Ordinal);
        TaskCompletionSource<bool>? allDone = null;

        void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (tasks == null)
            {
                return;
            }

            // 每项下载结束时会从 DownloadTasks 移除。
            foreach (object key in tasks.Keys)
            {
                if (key is string keyId)
                {
                    pending.Add(keyId);
                }
            }

            foreach (string keyId in pending.ToArray())
            {
                if (tasks.Contains(keyId))
                {
                    continue;
                }

                pending.Remove(keyId);
                if (IsFailed(market, keyId))
                {
                    failed.Add(keyId);
                }
            }

            if (pending.Count == 0)
            {
                allDone?.TrySetResult(true);
            }
        }

        if (notifier != null)
        {
            notifier.CollectionChanged += OnCollectionChanged;
        }

        try
        {
            allDone = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            foreach (string pluginId in order)
            {
                try
                {
                    market.RequestDownloadPlugin(pluginId);
                }
                catch (Exception ex)
                {
                    failed.Add(pluginId);
                    Log($"请求下载 {pluginId} 失败：{ex.Message}");
                }
            }

            if (order.Count == 0)
            {
                return;
            }

            // 等待全部下载结束，最多 10 分钟，避免永久挂起。
            using CancellationTokenSource timeout = new(TimeSpan.FromMinutes(10));
            await Task.WhenAny(allDone.Task, Task.Delay(Timeout.Infinite, timeout.Token));
        }
        finally
        {
            if (notifier != null)
            {
                notifier.CollectionChanged -= OnCollectionChanged;
            }
        }

        IReadOnlyList<string> failedDependencies = DependencyGraph.FailedDependencies(items, failed, rootId);
        bool rootFailed = failed.Contains(rootId);

        if (failed.Count == 0)
        {
            return;
        }

        string detail = string.Join(Environment.NewLine, failed.Select(x => "  · " + x));
        if (rootFailed)
        {
            await ShowResultDialogAsync("安装未完成",
                $"以下插件下载失败：{Environment.NewLine}{detail}" +
                Environment.NewLine + Environment.NewLine + "请检查网络或更换插件下载镜像后重试。");
        }
        else if (failedDependencies.Count > 0)
        {
            // 主插件已下载好，但依赖失败：明确告知不会影响主插件包本身，但可能导致无法使用。
            await ShowResultDialogAsync("部分依赖下载失败",
                $"主插件已下载完成，但以下依赖下载失败：{Environment.NewLine}{detail}" +
                Environment.NewLine + Environment.NewLine +
                "警告：缺少这些依赖，主插件可能在重启后无法正常加载或使用。" +
                "可以在插件市场重新尝试安装这些依赖，或稍后手动安装。" +
                Environment.NewLine + Environment.NewLine +
                "免责声明：ClassIsland+ 不对因缺少依赖导致的插件异常或数据损失负责。");
        }
    }

    private static bool IsFailed(IPluginMarketService market, string id)
    {
        try
        {
            if (market.MergedPlugins.TryGetValue(id, out PluginInfo? info) &&
                info?.DownloadProgress?.Exception != null)
            {
                return true;
            }

            object? tasks = market.GetType().GetProperty("DownloadTasks")?.GetValue(market);
            if (tasks is System.Collections.IDictionary dictionary)
            {
                foreach (System.Collections.DictionaryEntry entry in dictionary)
                {
                    if (entry.Key is string key && string.Equals(key, id, StringComparison.Ordinal) &&
                        entry.Value is ClassIsland.Core.Models.DownloadProgress { Exception: not null })
                    {
                        return true;
                    }
                }
            }
        }
        catch
        {
            // 状态读取失败时按未失败处理，避免过度报警。
        }

        return false;
    }

    private static Task ShowResultDialogAsync(string title, string message)
    {
        return Dispatcher.UIThread.InvokeAsync(async () =>
        {
            try
            {
                await new ContentDialog
                {
                    Title = title,
                    Content = new Avalonia.Controls.TextBlock
                    {
                        Text = message,
                        TextWrapping = Avalonia.Media.TextWrapping.Wrap
                    },
                    CloseButtonText = "知道了",
                    DefaultButton = ContentDialogButton.Close
                }.ShowAsync();
            }
            catch (Exception ex)
            {
                Console.WriteLine(LogPrefix + $"显示下载结果提示失败：{ex.Message}");
            }
        });
    }

    /// <summary>在插件市场详情页中定位并选中指定插件（用于「点击依赖查看详情」）。</summary>
    public void OpenPluginDetails(string id)
    {
        try
        {
            IUriNavigationService? navigation = IAppHost.TryGetService<IUriNavigationService>();
            navigation?.NavigateWrapped(new Uri($"classisland://app/settings/classisland.plugins?ci_selectPlugin={Uri.EscapeDataString(id)}"));
        }
        catch (Exception ex)
        {
            Log($"打开插件详情页失败：{ex.Message}");
        }
    }

    private void Log(string message)
    {
        if (_logger != null)
        {
            _logger.LogInformation("{Prefix}{Message}", LogPrefix, message);
        }
        else
        {
            Console.WriteLine(LogPrefix + message);
        }
    }
}
