using System.Collections.Specialized;
using System.IO;
using System.Reflection;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Models;
using ClassIsland.Core.Models.Plugin;
using ClassIsland.Shared;
using ClassIslandPlus.Core.Marketplace;
using HarmonyLib;
using Microsoft.Extensions.Logging;

namespace ClassIslandPlus.Marketplace;

/// <summary>
/// 插件下载增强：拦截 ClassIsland 内置的 <c>RequestDownloadPlugin</c>，在
/// 「ccipx 网页市场分块通道」「插件原始地址」「GitHub 镜像」多个候选源之间测速，
/// 从最快的可用源下载（失败按速度顺序回退），并用弹窗显示当前下载源与进度、支持取消。
///
/// 仍然复用 ClassIsland 自己的 DownloadTasks、插件包缓存目录与重启安装流程，
/// 因此界面与未来版本保持兼容。该拦截仅在用户启用「插件市场增强」时生效；
/// 使用原生市场设置时完全不改变其下载行为。
/// </summary>
public sealed class MarketplaceDownloadService
{
    private const string LogPrefix = "[IslandKit] ";
    private const string MarketServiceTypeName = "ClassIsland.Services.PluginMarketService";

    private readonly string _packageRoot;
    private readonly string _logPath;
    private readonly PluginPackageDownloader _downloader;
    private ILogger? _logger;
    private bool _installed;

    public MarketplaceDownloadService(string configDirectory, PluginPackageDownloader downloader)
    {
        _packageRoot = Path.Combine(ClassIsland.Core.CommonDirectories.AppCacheFolderPath, "PluginPackages");
        _logPath = Path.Combine(configDirectory, "Marketplace.log");
        _downloader = downloader;
        try
        {
            _logger = IAppHost.Host?.Services.GetService(typeof(ILoggerFactory)) is ILoggerFactory factory
                ? factory.CreateLogger("ClassIslandPlus.Marketplace.Download")
                : null;
        }
        catch
        {
            // 日志服务不可用时仍可工作。
        }
    }

    /// <summary>安装 Harmony 补丁。重复调用安全。</summary>
    public void Install()
    {
        if (_installed)
        {
            return;
        }

        try
        {
            Type? type = AccessTools.TypeByName(MarketServiceTypeName);
            MethodInfo? download = type == null
                ? null
                : AccessTools.Method(type, "RequestDownloadPlugin", [typeof(string)]);
            if (download == null)
            {
                Log("找不到内置插件下载方法，将不拦截下载请求。");
                return;
            }

            new Harmony("classislandplus.marketplace.download").Patch(
                download,
                prefix: new HarmonyMethod(typeof(MarketplaceDownloadService), nameof(DownloadPrefix)));
            _installed = true;
            Log("已启用多下载源测速与下载进度弹窗。");
        }
        catch (Exception ex)
        {
            Log($"启用多下载源下载失败：{ex.Message}");
        }
    }

    private static MarketplaceDownloadService? Current => IAppHost.TryGetService<MarketplaceDownloadService>();

    /// <summary>返回 false 表示由本服务接管，不再执行 ClassIsland 原生下载流程。</summary>
    private static bool DownloadPrefix(object __instance, string id)
    {
        MarketplaceDownloadService? service = Current;
        if (service == null || string.IsNullOrWhiteSpace(id))
        {
            return true;
        }

        // 只有启用「插件市场增强」时才改变下载通道；
        // 用户使用原生市场设置时不干预其下载行为。
        try
        {
            MarketplaceService? marketplace = IAppHost.TryGetService<MarketplaceService>();
            if (marketplace == null || !marketplace.Store.IsEnabled)
            {
                return true;
            }

            IPluginMarketService? market = IAppHost.TryGetService<IPluginMarketService>();
            if (market?.ResolveMarketPlugin(id) == null)
            {
                // 找不到任何插件条目时交回原生流程，避免吞掉错误提示。
                return true;
            }
        }
        catch
        {
            return true;
        }

        Avalonia.Threading.Dispatcher.UIThread.Post(
            () => _ = service.DownloadAsync(__instance, id),
            Avalonia.Threading.DispatcherPriority.Background);
        return false;
    }

    /// <summary>
    /// 测速选源下载插件包、校验 MD5、写入插件包缓存，并维护 ClassIsland 的下载进度与重启标志。
    /// </summary>
    private async Task DownloadAsync(object marketService, string id)
    {
        DownloadProgress? progress = null;
        DownloadProgressCenter.DownloadUiHandle? ui = null;
        object? tasksObject = marketService.GetType().GetProperty("DownloadTasks")?.GetValue(marketService);
        System.Collections.IDictionary? tasks = tasksObject as System.Collections.IDictionary;
        try
        {
            if (tasks?.Contains(id) == true)
            {
                Log($"{id} 已在下载队列中。");
                return;
            }

            IPluginMarketService? market = IAppHost.TryGetService<IPluginMarketService>();
            PluginIndexItem? item = market?.ResolveMarketPlugin(id);
            if (item == null)
            {
                Log($"找不到插件 {id} 的市场条目，交回原生下载流程。");
                return;
            }

            MarketplaceService? marketplace = IAppHost.TryGetService<MarketplaceService>();
            MarketplacePlugin? plugin = marketplace?.FindPlugin(id);
            string downloadUrl = item.DownloadUrl;
            string expectedMd5 = item.DownloadMd5;
            string chunkManifestPath = plugin?.ChunkManifestPath ?? "";

            progress = new DownloadProgress { IsDownloading = true, Progress = 0 };
            if (tasks != null)
            {
                tasks[id] = progress;
            }

            string pluginName = string.IsNullOrWhiteSpace(item.Manifest?.Name) ? id : item.Manifest.Name;
            ui = DownloadProgressCenter.Instance.Add(id, pluginName, () =>
            {
                try { progress.Cancel(); }
                catch { /* 忽略 */ }
            });

            Log($"开始下载插件：{id}（候选源：网页分块 / 原始地址 / GitHub 镜像）");
            byte[] package = await _downloader.DownloadAsync(
                id,
                downloadUrl,
                expectedMd5,
                chunkManifestPath,
                source => ui.SetSource("下载源：" + source),
                (value, status) =>
                {
                    if (!double.IsNaN(value) && value >= 0)
                    {
                        progress.Progress = Math.Min(value, 100);
                    }

                    ui.SetProgress(value, status);
                },
                progress.CancellationToken);

            Directory.CreateDirectory(_packageRoot);
            string destination = Path.Combine(_packageRoot, id + ".cipx");
            string tmp = destination + ".tmp";
            await File.WriteAllBytesAsync(tmp, package);
            File.Move(tmp, destination, overwrite: true);

            progress.Progress = 100;
            ui.SetProgress(100, "下载完成，重启后安装");
            MarkRestartRequired(marketService, id);
            Log($"插件 {id} 已下载并放入安装队列，重启 ClassIsland 后自动安装。");
        }
        catch (OperationCanceledException)
        {
            if (progress != null)
            {
                progress.Exception = new OperationCanceledException("下载已取消。");
            }

            Log($"插件 {id} 下载已取消。");
        }
        catch (Exception ex)
        {
            if (progress != null)
            {
                progress.Exception = ex;
            }

            Log($"插件 {id} 下载失败：{ex.Message}");
        }
        finally
        {
            if (progress != null)
            {
                progress.IsDownloading = false;
            }

            if (tasks?.Contains(id) == true)
            {
                tasks.Remove(id);
            }

            ui?.Complete();
        }
    }

    private static void MarkRestartRequired(object marketService, string id)
    {
        try
        {
            ((IPluginMarketService)marketService).MergedPlugins.TryGetValue(id, out PluginInfo? info);
            if (info != null)
            {
                info.RestartRequired = true;
            }

            marketService.GetType().GetMethod("BindDownloadTasks", BindingFlags.Instance |
                BindingFlags.NonPublic | BindingFlags.Public)?.Invoke(marketService, null);

            // C# 事件的 RaiseMethod 为 null，需要从编译器生成的后台字段取出委托来触发。
            FieldInfo? eventField = marketService.GetType().GetField("RestartRequested",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            (eventField?.GetValue(marketService) as EventHandler)?.Invoke(marketService, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            Console.WriteLine(LogPrefix + $"更新重启标志失败：{ex.Message}");
        }
    }

    private void Log(string message)
    {
        if (_logger != null)
        {
            _logger.LogInformation("{Prefix}{Message}", LogPrefix, message);
        }

        Console.WriteLine(LogPrefix + message);
        try
        {
            string? folder = Path.GetDirectoryName(_logPath);
            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(folder);
            }

            File.AppendAllText(_logPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [下载] {message}{Environment.NewLine}");
        }
        catch
        {
            // 日志写入失败不影响下载。
        }
    }
}
