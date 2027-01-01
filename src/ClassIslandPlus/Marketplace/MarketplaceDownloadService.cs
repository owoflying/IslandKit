using System.Collections.Specialized;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Models;
using ClassIsland.Core.Models.Plugin;
using ClassIsland.Shared;
using ClassIslandPlus.Core.Marketplace;
using HarmonyLib;
using Microsoft.Extensions.Logging;

namespace ClassIslandPlus.Marketplace;

/// <summary>
/// 复用 ccipx 网页插件市场的分块下载通道来安装插件。
///
/// 背景：ClassIsland 内置的 <c>RequestDownloadPlugin</c> 直接使用 GitHub releases 直链，
/// 在弱网/国内网络下经常失败；网页端则把 .cipx 切成 192KB 的小块放在站内静态目录并缓存，
/// 因此下载稳定得多。这里用 Harmony 前缀拦截内置下载请求，改为同样的分块下载，
/// 并复用 ClassIsland 自己的 DownloadTasks 进度对象与插件包缓存，保证原生界面与重启安装流程不变。
/// 该拦截仅在用户启用「插件市场增强」时生效；使用原生插件市场时完全不干预其下载行为。
/// </summary>
public sealed class MarketplaceDownloadService
{
    private const string LogPrefix = "[ClassIsland+] ";
    private const string MarketServiceTypeName = "ClassIsland.Services.PluginMarketService";

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(60) };
    private readonly string _packageRoot;
    private readonly string _logPath;
    private ILogger? _logger;
    private bool _installed;
    private MarketplaceService? _marketplace;

    public MarketplaceDownloadService(string configDirectory)
    {
        _packageRoot = Path.Combine(ClassIsland.Core.CommonDirectories.AppCacheFolderPath, "PluginPackages");
        _logPath = Path.Combine(configDirectory, "Marketplace.log");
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
            Log("已把插件下载切换为网页市场的分块下载通道。");
        }
        catch (Exception ex)
        {
            Log($"切换插件下载通道失败：{ex.Message}");
        }
    }

    private static MarketplaceDownloadService? Current => IAppHost.TryGetService<MarketplaceDownloadService>();

    /// <summary>返回 false 表示由本服务接管，不再执行 ClassIsland 的 GitHub 直链下载。</summary>
    private static bool DownloadPrefix(object __instance, string id)
    {
        MarketplaceDownloadService? service = Current;
        if (service == null || string.IsNullOrWhiteSpace(id))
        {
            return true;
        }

        // 只有启用「插件市场增强」（替换内置市场）时才改变下载通道；
        // 用户使用原生插件市场时不干预其下载行为。
        try
        {
            MarketplaceService? marketplace = IAppHost.TryGetService<MarketplaceService>();
            if (marketplace == null || !marketplace.Store.IsEnabled)
            {
                return true;
            }
        }
        catch
        {
            return true;
        }

        // 找不到网页分块清单时不拦截，交回原生下载流程作为兜底。
        if (!service.TryGetChunkManifestPath(id, out _))
        {
            LogStatic(service, $"插件 {id} 没有网页分块下载清单，交回原生下载流程。");
            return true;
        }

        Avalonia.Threading.Dispatcher.UIThread.Post(
            () => _ = service.DownloadAsync(__instance, id),
            Avalonia.Threading.DispatcherPriority.Background);
        return false;
    }

    /// <summary>从当前网页市场数据中查找插件的分块清单路径。</summary>
    private bool TryGetChunkManifestPath(string id, out string path)
    {
        path = "";
        try
        {
            _marketplace ??= IAppHost.TryGetService<MarketplaceService>();
            MarketplacePlugin? plugin = _marketplace?.Plugins
                .FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.Ordinal));
            if (plugin != null && !string.IsNullOrWhiteSpace(plugin.ChunkManifestPath))
            {
                path = plugin.ChunkManifestPath;
                return true;
            }

            // 网页市场服务尚未刷新时，直接从 ClassIsland 索引里尝试推导清单地址。
            IPluginMarketService? market = IAppHost.TryGetService<IPluginMarketService>();
            if (market?.ResolveMarketPlugin(id) != null)
            {
                path = $"/cipx-chunks/latest__{SanitizeId(id)}/manifest.json";
                return true;
            }
        }
        catch (Exception ex)
        {
            Log($"查找分块清单失败：{ex.Message}");
        }

        return false;
    }

    private static string SanitizeId(string id)
    {
        return System.Text.RegularExpressions.Regex.Replace(id, "[^a-zA-Z0-9._-]", "_");
    }

    /// <summary>
    /// 按网页端方式分块下载、校验 MD5、写入插件包缓存，并维护 ClassIsland 的下载进度与重启标志。
    /// </summary>
    private async Task DownloadAsync(object marketService, string id)
    {
        DownloadProgress? progress = null;
        object? tasksObject = marketService.GetType().GetProperty("DownloadTasks")?.GetValue(marketService);
        System.Collections.IDictionary? tasks = tasksObject as System.Collections.IDictionary;
        try
        {
            if (!TryGetChunkManifestPath(id, out string manifestPath))
            {
                return;
            }

            if (tasks?.Contains(id) == true)
            {
                Log($"{id} 已在下载队列中。");
                return;
            }

            progress = new DownloadProgress { IsDownloading = true, Progress = 0 };
            if (tasks != null)
            {
                tasks[id] = progress;
            }

            Log($"开始从网页市场分块下载插件：{id}");
            byte[] package = await DownloadByChunksAsync(manifestPath, progress);
            string expectedMd5 = GetExpectedMd5(id);
            if (!string.IsNullOrWhiteSpace(expectedMd5) &&
                !string.Equals(ComputeMd5(package), expectedMd5, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("插件包 MD5 校验失败，文件可能被篡改或下载不完整。");
            }

            Directory.CreateDirectory(_packageRoot);
            string destination = Path.Combine(_packageRoot, id + ".cipx");
            string tmp = destination + ".tmp";
            await File.WriteAllBytesAsync(tmp, package);
            File.Move(tmp, destination, overwrite: true);

            progress.Progress = 100;
            MarkRestartRequired(marketService, id);
            Log($"插件 {id} 已下载并放入安装队列，重启 ClassIsland 后自动安装。");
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
        }
    }

    private async Task<byte[]> DownloadByChunksAsync(string manifestPath, DownloadProgress progress)
    {
        string manifestUrl = manifestPath.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? manifestPath
            : MarketplaceService.SiteRoot + (manifestPath.StartsWith('/') ? "" : "/") + manifestPath;

        string json = await _http.GetStringAsync(manifestUrl);
        MarketplaceChunkManifest? manifest = MarketplacePayloadParser.ParseChunkManifest(json);
        if (manifest == null)
        {
            throw new InvalidDataException("网页市场的分块下载清单无效。");
        }

        IReadOnlyList<string> urls = MarketplacePayloadParser.ResolveChunkUrls(
            MarketplaceService.SiteRoot, manifestUrl, manifest.Chunks);
        byte[][] buffers = new byte[urls.Count][];
        int completed = 0;
        using SemaphoreSlim semaphore = new(4);
        Task[] workers = urls.Select(async (url, index) =>
        {
            await semaphore.WaitAsync();
            try
            {
                byte[] bytes = await GetWithRetryAsync(url);
                string? expected = manifest.ChunkMd5s != null && index < manifest.ChunkMd5s.Count
                    ? manifest.ChunkMd5s[index]
                    : null;
                if (!string.IsNullOrWhiteSpace(expected) &&
                    !string.Equals(ComputeMd5(bytes), expected, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException($"分块 {index} 的 MD5 校验失败。");
                }

                buffers[index] = bytes;
            }
            finally
            {
                int done = Interlocked.Increment(ref completed);
                progress.Progress = (double)done / urls.Count * 95;
                semaphore.Release();
            }
        }).ToArray();

        await Task.WhenAll(workers);

        byte[] result = new byte[buffers.Sum(x => x.Length)];
        int offset = 0;
        foreach (byte[] buffer in buffers)
        {
            Buffer.BlockCopy(buffer, 0, result, offset, buffer.Length);
            offset += buffer.Length;
        }

        if (manifest.TotalSize > 0 && result.Length != manifest.TotalSize)
        {
            throw new InvalidDataException($"下载大小 {result.Length} 与清单记录 {manifest.TotalSize} 不一致。");
        }

        string? overall = string.IsNullOrWhiteSpace(manifest.Md5) ? null : manifest.Md5;
        if (!string.IsNullOrWhiteSpace(overall) &&
            !string.Equals(ComputeMd5(result), overall, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("合并后的插件包 MD5 校验失败。");
        }

        return result;
    }

    /// <summary>分块下载带重试与退避，应对不稳定网络。</summary>
    private async Task<byte[]> GetWithRetryAsync(string url)
    {
        for (int attempt = 0; attempt < MarketplaceFetchPolicy.MaxAttempts; attempt++)
        {
            try
            {
                return await _http.GetByteArrayAsync(url);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                if (!MarketplaceFetchPolicy.ShouldRetry(attempt, false, false))
                {
                    throw;
                }

                await Task.Delay(MarketplaceFetchPolicy.GetRetryDelayMs(attempt));
            }
        }

        throw new HttpRequestException("分块下载重试失败。");
    }

    private static string GetExpectedMd5(string id)
    {
        try
        {
            MarketplaceService? service = IAppHost.TryGetService<MarketplaceService>();
            return service?.Plugins.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.Ordinal))?.DownloadMd5 ?? "";
        }
        catch
        {
            return "";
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

    private static string ComputeMd5(byte[] data) => Convert.ToHexString(MD5.HashData(data));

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

    private static void LogStatic(MarketplaceDownloadService service, string message) => service.Log(message);
}
