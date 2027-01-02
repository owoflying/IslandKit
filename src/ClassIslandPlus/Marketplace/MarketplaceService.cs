using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Avalonia.Threading;
using ClassIsland.Core;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Models.Plugin;
using ClassIsland.Core.Models.UriNavigation;
using ClassIsland.Shared;
using ClassIslandPlus.Core.Dependencies;
using ClassIslandPlus.Core.Marketplace;
using ClassIslandPlus.Dependencies;
using FluentAvalonia.UI.Controls;
using HarmonyLib;
using Microsoft.Extensions.Logging;

namespace ClassIslandPlus.Marketplace;

/// <summary>
/// 插件市场增强服务：把 <c>https://ccipx.minisvc.com/about</c> 对应的网页插件市场
/// 注册为额外的 ClassIsland 插件源（官方源保留），由 ClassIsland 自己合并多个源并渲染，
/// 同时提供网站自带安装路径与下载回退流程。
///
/// 设计要点（面向未来兼容）：
/// - 不改 ClassIsland 的任何文件：网页插件源写成标准 <c>PluginsIndex/&lt;源ID&gt;/index.v2.json</c>，
///   再通过 Harmony 把它加入 ClassIsland 的插件源列表，与官方源一起由 ClassIsland
///   自己的 <c>LoadPluginSource</c> 合并；界面与未来版本保持一致。
/// - 网站自带的 ClassIsland 安装方式（<c>classisland://app/plugin/install</c>）优先；
///   只有当确认是 ClassIsland 下载源或自带插件市场问题时，才回退到网站下载并自动安装。
/// - 找不到任何关键 API 时降级为不生效并记录日志，绝不影响 ClassIsland 启动。
/// </summary>
public sealed class MarketplaceService
{
    /// <summary>网页插件市场首页。</summary>
    public const string SiteRoot = "https://ccipx.minisvc.com";

    /// <summary>网页插件市场关于页（项目来源）。</summary>
    public const string AboutUrl = "https://ccipx.minisvc.com/about";

    /// <summary>开源项目主页。</summary>
    public const string ProjectUrl = "https://github.com/MINIOpenSource/classisland-marketplace";

    /// <summary>网页市场作为额外插件源时使用的源 ID（与官方 Default 源并列，不覆盖）。</summary>
    public const string CcipxSourceId = "classislandplus.ccipx";

    private const string LogPrefix = "[IslandKit] ";
    private const string PluginMarketServiceTypeName = "ClassIsland.Services.PluginMarketService";
    private const string SettingsTypeName = "ClassIsland.Models.Settings";
    private const string InstallUriPath = "app/plugin/install";

    private static readonly JsonSerializerOptions IndexJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(30) };
    private readonly MarketplaceSettingsStore _store;
    private readonly string _indexPath;
    private readonly string _packageRoot;
    private readonly string _cachePath;
    private readonly string _testEntriesPath;
    private readonly string _iconCacheDirectory;
    private readonly string _readmeCacheDirectory;
    private readonly object _assetsGate = new();
    private Task? _assetsTask;
    private readonly object _refreshGate = new();
    private ILogger? _logger;
    private bool _patchInstalled;
    private bool _uriHandlerInstalled;
    private bool _isRefreshing;
    private bool _bypassRefresh;
    private IReadOnlyList<MarketplacePlugin> _plugins = [];

    public MarketplaceService(string configDirectory)
    {
        _http.DefaultRequestHeaders.TryAddWithoutValidation(
            "User-Agent", MarketplaceFetchPolicy.UserAgent);
        _store = new MarketplaceSettingsStore(Path.Combine(configDirectory, "Marketplace.json"));
        if (_store.LastError != null)
        {
            Log(_store.LastError);
        }

        try
        {
            _logger = IAppHost.Host?.Services.GetService(typeof(ILoggerFactory)) is ILoggerFactory factory
                ? factory.CreateLogger("ClassIslandPlus.Marketplace")
                : null;
        }
        catch
        {
            // 日志服务不可用时仍然可以工作。
        }

        _indexPath = Path.Combine(CommonDirectories.AppConfigPath, "PluginsIndex", CcipxSourceId, "index.v2.json");
        _packageRoot = Path.Combine(CommonDirectories.AppCacheFolderPath, "PluginPackages");
        _cachePath = Path.Combine(configDirectory, "MarketplaceIndex.html.cache");
        _testEntriesPath = Path.Combine(configDirectory, "TestIndexEntries.json");
        _iconCacheDirectory = Path.Combine(CommonDirectories.AppCacheFolderPath, "ClassIslandPlus", "MarketIcons");
        _readmeCacheDirectory = Path.Combine(CommonDirectories.AppCacheFolderPath, "ClassIslandPlus", "MarketReadmes");
    }

    public MarketplaceSettingsStore Store => _store;

    public IReadOnlyList<MarketplacePlugin> Plugins => _plugins;

    /// <summary>按插件 ID 查找网页市场的插件数据。</summary>
    public MarketplacePlugin? FindPlugin(string id)
    {
        return _plugins.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.Ordinal));
    }

    public string StatusMessage { get; private set; } = "";

    public bool IsRefreshing => _isRefreshing;

    /// <summary>设置变化事件（供设置页刷新状态）。</summary>
    public event EventHandler? StateChanged;

    /// <summary>安装 Harmony 补丁与 URI 处理。重复调用安全。</summary>
    public void Install()
    {
        if (_patchInstalled)
        {
            return;
        }

        try
        {
            Type? marketType = AccessTools.TypeByName(PluginMarketServiceTypeName);
            MethodInfo? refresh = marketType == null ? null : AccessTools.Method(marketType, "RefreshPluginSourceAsync");
            if (refresh != null)
            {
                new Harmony("classislandplus.marketplace.refresh").Patch(
                    refresh,
                    prefix: new HarmonyMethod(typeof(MarketplaceService), nameof(RefreshPrefix)));
            }
            else
            {
                Log("找不到内置插件市场的刷新方法，已跳过插件源增强。");
            }

            MethodInfo? getIndexInfos = marketType == null ? null : AccessTools.Method(marketType, "GetIndexInfos");
            if (getIndexInfos != null)
            {
                new Harmony("classislandplus.marketplace.sources").Patch(
                    getIndexInfos,
                    postfix: new HarmonyMethod(typeof(MarketplaceService), nameof(GetIndexInfosPostfix)));
            }
            else
            {
                Log("找不到内置插件源的枚举方法，网页插件源无法合并显示。");
            }

            _patchInstalled = true;
            InstallUriHandler();
            _store.Changed += (_, _) => StateChanged?.Invoke(this, EventArgs.Empty);

            if (_store.IsEnabled)
            {
                // 启用状态下，异步刷新网页插件源并重新加载全部插件源（与官方源合并）。
                _ = RefreshAllSourcesAsync();
            }
        }
        catch (Exception ex)
        {
            Log($"安装插件市场增强失败：{ex.Message}");
        }
    }

    /// <summary>
    /// Harmony 前缀：启用时刷新网页插件源并顺手刷新官方源，最后重新加载全部插件源，
    /// 使官方源与网页插件源合并生效（不再用单一源替换官方源）。
    /// 通过 <c>ref Task __result</c> 返回异步任务，保持原方法签名与调用方语义。
    /// </summary>
    private static bool RefreshPrefix(object __instance, ref Task __result)
    {
        MarketplaceService? service = Current;
        if (service == null || !service._store.IsEnabled || service._bypassRefresh)
        {
            return true;
        }

        __result = service.RefreshAndLoadAsync(__instance) ?? Task.CompletedTask;
        return false;
    }

    private static MarketplaceService? Current => IAppHost.TryGetService<MarketplaceService>();

    /// <summary>
    /// Harmony 后置补丁：把网页插件源加到源列表最前面，让官方源在其后加载，
    /// 同一插件以官方源为准；网页源只补充官方源没有的插件。
    /// 原生刷新会把每个源都当作 zip 下载，网页源不是 zip，因此在原生刷新期间跳过追加。
    /// </summary>
    private static void GetIndexInfosPostfix(ref IEnumerable<PluginIndexInfo> __result)
    {
        MarketplaceService? service = Current;
        if (service == null || !service._store.IsEnabled || service._bypassRefresh)
        {
            return;
        }

        try
        {
            PluginIndexInfo ccipx = new()
            {
                Id = CcipxSourceId,
                Url = SiteRoot + "/",
                SelectedMirror = "github"
            };
            __result = new[] { ccipx }.Concat(__result ?? []);
        }
        catch (Exception ex)
        {
            service.Log($"追加网页插件源失败：{ex.Message}");
        }
    }

    private async Task RefreshAndLoadAsync(object marketService)
    {
        await RefreshIndexAsync();

        // 同时刷新官方插件源（官方源保持启用，与网页源合并）。
        try
        {
            _bypassRefresh = true;
            try
            {
                await ((IPluginMarketService)marketService).RefreshPluginSourceAsync();
            }
            finally
            {
                _bypassRefresh = false;
            }
        }
        catch (Exception ex)
        {
            Log($"刷新官方插件源失败，继续使用已缓存数据：{ex.Message}");
        }

        // 统一重新加载，确保两种插件源都进入 MergedPlugins。
        try
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                ((IPluginMarketService)marketService).LoadPluginSource();
            });
        }
        catch (Exception ex)
        {
            Log($"重新加载插件源失败：{ex.Message}");
        }
    }

    /// <summary>
    /// 手动刷新：抓取网页插件源数据后重新加载全部插件源（与官方源合并）。
    /// </summary>
    public async Task<bool> RefreshAllSourcesAsync()
    {
        bool ok = await RefreshIndexAsync();
        try
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                IPluginMarketService? market = IAppHost.TryGetService<IPluginMarketService>();
                market?.LoadPluginSource();
            });
        }
        catch (Exception ex)
        {
            Log($"重新加载插件源失败：{ex.Message}");
        }

        return ok;
    }

    /// <summary>从网页市场首页抓取并解析插件列表，写入 ClassIsland 的标准索引文件。</summary>
    public async Task<bool> RefreshIndexAsync()
    {
        lock (_refreshGate)
        {
            if (_isRefreshing)
            {
                return false;
            }

            _isRefreshing = true;
        }

        try
        {
            // 与网页端一致，弱网时先用上一次成功缓存的页面，再尝试网络并重试。
            string html = await FetchHomepageAsync();
            string payload = MarketplacePayloadParser.ExtractNextFPayload(html);
            IReadOnlyList<MarketplacePlugin> plugins = MarketplacePayloadParser.ParsePlugins(payload);
            if (plugins.Count == 0)
            {
                StatusMessage = "未能从网页插件市场读取到插件列表。";
                Log(StatusMessage);
                return false;
            }

            _plugins = plugins;
            // 静态资源已缓存过时可立即写索引；否则后台缓存完成后重写，
            // 下次启动或刷新时 ClassIsland 会自动用上本地图标与 README。
            WriteIndexFile(plugins);
            StartAssetCaching(plugins);
            StatusMessage = $"已从 ccipx 读取 {plugins.Count} 个插件。";
            Log(StatusMessage);
            StateChanged?.Invoke(this, EventArgs.Empty);
            return true;
        }
        catch (Exception ex)
        {
            StatusMessage = $"刷新网页插件市场失败：{ex.Message}";
            Log(StatusMessage);
            return false;
        }
        finally
        {
            lock (_refreshGate)
            {
                _isRefreshing = false;
            }

            StateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// 获取首页 HTML：网络优先并带重试/退避；网络失败时回退到上次成功保存的缓存，
    /// 从而在不稳定网络下仍能显示完整的插件列表、图标与详情。
    /// </summary>
    private async Task<string> FetchHomepageAsync()
    {
        bool hasCache = File.Exists(_cachePath);
        string? cached = hasCache ? TryReadCache() : null;
        hasCache = cached != null;

        Exception? lastError = null;
        for (int attempt = 0; attempt < MarketplaceFetchPolicy.MaxAttempts; attempt++)
        {
            try
            {
                IReadOnlyList<string> urls = MarketplaceFetchPolicy.GetIndexPageUrls(
                    SiteRoot, DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString());
                foreach (string url in urls)
                {
                    string html = await _http.GetStringAsync(url);
                    string payload = MarketplacePayloadParser.ExtractNextFPayload(html);
                    if (MarketplacePayloadParser.ParsePlugins(payload).Count == 0)
                    {
                        throw new InvalidDataException("首页中未找到有效的插件索引数据。");
                    }

                    TryWriteCache(html);
                    if (attempt > 0)
                    {
                        Log($"网页插件市场在第 {attempt + 1} 次尝试后读取成功。");
                    }

                    return html;
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidDataException)
            {
                lastError = ex;
                if (!MarketplaceFetchPolicy.ShouldRetry(attempt, ex is not HttpRequestException && ex is not InvalidDataException, hasCache))
                {
                    break;
                }

                int delay = MarketplaceFetchPolicy.GetRetryDelayMs(attempt);
                await Task.Delay(delay);
            }
        }

        MarketplaceFetchSource? source = MarketplaceFetchPolicy.ResolveSource(false, hasCache);
        if (source == MarketplaceFetchSource.Cache && cached != null)
        {
            Log($"网络读取失败（{lastError?.Message}），已回退到上次缓存的插件索引。");
            return cached;
        }

        throw lastError ?? new InvalidDataException("无法读取网页插件市场数据。");
    }

    private string? TryReadCache()
    {
        try
        {
            string html = File.ReadAllText(_cachePath);
            string payload = MarketplacePayloadParser.ExtractNextFPayload(html);
            return MarketplacePayloadParser.ParsePlugins(payload).Count > 0 ? html : null;
        }
        catch
        {
            return null;
        }
    }

    private void TryWriteCache(string html)
    {
        try
        {
            string? folder = Path.GetDirectoryName(_cachePath);
            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(folder);
            }

            string tmp = _cachePath + ".tmp";
            File.WriteAllText(tmp, html);
            File.Move(tmp, _cachePath, overwrite: true);
        }
        catch (Exception ex)
        {
            Log($"保存网页索引缓存失败：{ex.Message}");
        }
    }

    /// <summary>把网页数据写成 ClassIsland 认识的标准 <c>index.v2.json</c>。</summary>
    private void WriteIndexFile(IReadOnlyList<MarketplacePlugin> plugins)
    {
        string? directory = Path.GetDirectoryName(_indexPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        List<object> items = [];
        foreach (MarketplacePlugin plugin in plugins)
        {
            // 网页端把图标与 README 缓存在自己的静态站点上，弱网时比 GitHub raw 稳定得多；
            // 只有在网站没有缓存副本时才退回原始地址。
            string iconPath = ResolveLocalIcon(plugin, ResolveSiteAsset(plugin.CachedIconFileMin, "/icons/", plugin.IconUrl));
            string readme = ResolveLocalReadme(plugin,
                string.IsNullOrWhiteSpace(plugin.LocalReadmePath)
                    ? plugin.ReadmeUrl
                    : SiteRoot + plugin.LocalReadmePath);
            object[] dependencies = ParseDependencies(plugin.DependenciesJson);

            items.Add(new
            {
                DownloadUrl = plugin.DownloadUrl,
                DownloadMd5 = plugin.DownloadMd5,
                Manifest = new
                {
                    EntranceAssembly = "",
                    Name = plugin.Name,
                    Id = plugin.Id,
                    Description = plugin.Description,
                    Icon = "icon.png",
                    Readme = readme,
                    Url = plugin.ProjectUrl,
                    Version = plugin.Version,
                    ApiVersion = string.IsNullOrWhiteSpace(plugin.ApiVersion) ? "2.0.0.0" : plugin.ApiVersion,
                    Author = plugin.Author,
                    Dependencies = dependencies
                },
                RealIconPath = iconPath,
                DownloadCount = plugin.DownloadCount,
                StarsCount = plugin.StarsCount
            });
        }

        // 可选的本地测试条目：存在 TestIndexEntries.json 时，把它里面的插件条目
        // 追加到生成的索引中（用于依赖选择窗口等功能的测试，不影响正常数据源）。
        AppendTestEntries(items);

        object index = new
        {
            Plugins = items,
            DownloadMirrors = new Dictionary<string, string> { ["github"] = "https://github.com" }
        };

        string tmp = _indexPath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(index, IndexJsonOptions));
        File.Move(tmp, _indexPath, overwrite: true);
    }

    private void AppendTestEntries(List<object> items)
    {
        try
        {
            if (!File.Exists(_testEntriesPath))
            {
                return;
            }

            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(_testEntriesPath));
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return;
            }

            foreach (JsonElement element in document.RootElement.EnumerateArray())
            {
                items.Add(element.Clone());
            }

            Log($"已从 {Path.GetFileName(_testEntriesPath)} 追加 {document.RootElement.GetArrayLength()} 个测试条目。");
        }
        catch (Exception ex)
        {
            Log($"读取本地测试条目失败：{ex.Message}");
        }
    }

    /// <summary>启动一次后台静态资源缓存（图标 + README），重复调用不会并发重复执行。</summary>
    private void StartAssetCaching(IReadOnlyList<MarketplacePlugin> plugins)
    {
        lock (_assetsGate)
        {
            if (_assetsTask is { IsCompleted: false })
            {
                return;
            }

            _assetsTask = Task.Run(async () =>
            {
                try
                {
                    await CacheAssetsAsync(plugins);
                    // 缓存完成后重写索引，让图标与 README 指向本地文件（纯文件写入，无需 UI 线程）。
                    WriteIndexFile(plugins);
                    StateChanged?.Invoke(this, EventArgs.Empty);
                }
                catch (Exception ex)
                {
                    Log($"缓存网页市场静态资源失败：{ex.Message}");
                }
            });
        }
    }

    /// <summary>
    /// 把网站缓存的小图标与 README 下载到本地目录，已存在的不重复下载。
    /// 单个资源失败不影响其它资源。
    /// </summary>
    private async Task CacheAssetsAsync(IReadOnlyList<MarketplacePlugin> plugins)
    {
        try
        {
            Directory.CreateDirectory(_iconCacheDirectory);
            Directory.CreateDirectory(_readmeCacheDirectory);
        }
        catch (Exception ex)
        {
            Log($"创建静态资源缓存目录失败：{ex.Message}");
            return;
        }

        using SemaphoreSlim semaphore = new(4);
        List<Task> tasks = [];
        foreach (MarketplacePlugin plugin in plugins)
        {
            tasks.Add(CacheAssetAsync(plugin.CachedIconFileMin, "/icons/",
                Path.Combine(_iconCacheDirectory, plugin.Id + Path.GetExtension(plugin.CachedIconFileMin ?? "")),
                plugin.Id, semaphore));
            tasks.Add(CacheAssetAsync(
                string.IsNullOrWhiteSpace(plugin.LocalReadmePath) ? null : Path.GetFileName(plugin.LocalReadmePath),
                "/readmes/",
                Path.Combine(_readmeCacheDirectory, plugin.Id + ".md"),
                plugin.Id, semaphore));
        }

        try
        {
            await Task.WhenAll(tasks);
        }
        catch
        {
            // 单个任务内部已捕获异常。
        }
    }

    private async Task CacheAssetAsync(string? fileName, string remoteFolder, string localPath, string pluginId, SemaphoreSlim semaphore)
    {
        if (string.IsNullOrWhiteSpace(fileName) || File.Exists(localPath))
        {
            return;
        }

        string url = SiteRoot + remoteFolder + fileName;
        await semaphore.WaitAsync();
        try
        {
            byte[] bytes = await _http.GetByteArrayAsync(url);
            string tmp = localPath + ".tmp";
            await File.WriteAllBytesAsync(tmp, bytes);
            File.Move(tmp, localPath, overwrite: true);
        }
        catch (Exception ex)
        {
            Log($"缓存资源 {pluginId}（{fileName}）失败：{ex.Message}");
        }
        finally
        {
            semaphore.Release();
        }
    }

    /// <summary>优先返回网站本地缓存的资源地址，没有缓存时退回原始地址。</summary>
    private static string ResolveSiteAsset(string? cachedFile, string folder, string fallback)
    {
        return string.IsNullOrWhiteSpace(cachedFile)
            ? fallback
            : SiteRoot + folder + cachedFile;
    }

    /// <summary>若图标已缓存到本地，则返回本地绝对路径，弱网下无需再访问网络。</summary>
    private string ResolveLocalIcon(MarketplacePlugin plugin, string fallback)
    {
        if (!string.IsNullOrWhiteSpace(plugin.CachedIconFileMin))
        {
            string local = Path.Combine(_iconCacheDirectory, plugin.Id + Path.GetExtension(plugin.CachedIconFileMin));
            if (File.Exists(local))
            {
                return local;
            }
        }

        return fallback;
    }

    /// <summary>若 README 已缓存到本地，返回本地绝对路径，弱网下详情页无需访问网络。</summary>
    private string ResolveLocalReadme(MarketplacePlugin plugin, string fallback)
    {
        if (!string.IsNullOrWhiteSpace(plugin.LocalReadmePath))
        {
            string local = Path.Combine(_readmeCacheDirectory, plugin.Id + ".md");
            if (File.Exists(local))
            {
                return local;
            }
        }

        return fallback;
    }

    private static object[] ParseDependencies(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<object[]>(json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>
    /// 注册网站自带的 <c>classisland://app/plugin/install</c> 安装路径。
    /// 若 ClassIsland 未来已内置该路径，则不重复注册，直接复用自带流程。
    /// </summary>
    private void InstallUriHandler()
    {
        if (_uriHandlerInstalled)
        {
            return;
        }

        try
        {
            IUriNavigationService? navigation = IAppHost.TryGetService<IUriNavigationService>();
            if (navigation == null)
            {
                return;
            }

            // 通过反射调用 internal 的 HandleAppNavigation；未来若成为公开 API 也能兼容。
            MethodInfo? handle = navigation.GetType().GetMethod(
                "HandleAppNavigation",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (handle == null)
            {
                Log("找不到 URI 导航注册方法，网站自带安装按钮将由 ClassIsland 自身处理。");
            }
            else
            {
                Action<UriNavigationEventArgs> action = OnInstallUriNavigated;
                handle.Invoke(navigation, ["plugin/install", action]);
                Log("已注册网站自带的 ClassIsland 安装路径。");
            }

            _uriHandlerInstalled = true;
        }
        catch (Exception ex)
        {
            // 已注册或 API 变化时都不视为错误，回退流程仍可用。
            Log($"注册网站安装路径时跳过（可能已由 ClassIsland 内置）：{ex.Message}");
            _uriHandlerInstalled = true;
        }
    }

    /// <summary>网站自带安装按钮触发时的处理。</summary>
    private void OnInstallUriNavigated(UriNavigationEventArgs args)
    {
        string id = ExtractId(args.Uri);
        if (string.IsNullOrWhiteSpace(id))
        {
            Log("网站安装链接缺少插件 ID。");
            return;
        }

        _ = InstallAsync(id);
    }

    private static string ExtractId(Uri uri)
    {
        string query = uri.Query.TrimStart('?');
        foreach (string pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = pair.Split('=', 2);
            if (parts.Length == 2 && string.Equals(parts[0], "id", StringComparison.OrdinalIgnoreCase))
            {
                return Uri.UnescapeDataString(parts[1]);
            }
        }

        return "";
    }

    /// <summary>
    /// 默认安装流程：优先网站自带的 ClassIsland 安装方式；
    /// 确认是 ClassIsland 下载源或自带插件市场问题时，回退到网站下载并自动安装。
    /// </summary>
    public async Task InstallAsync(string id)
    {
        MarketplaceSettings settings = _store.Snapshot();
        if (!settings.Enabled)
        {
            Log("插件市场增强未启用，已忽略安装请求。");
            return;
        }

        if (!settings.DisclaimerAccepted)
        {
            bool accepted = await ShowDisclaimerAsync();
            if (!accepted)
            {
                Log("用户未接受免责声明，已取消安装。");
                return;
            }

            _store.DisclaimerAccepted = true;
            settings = _store.Snapshot();
        }

        MarketplaceInstallMode mode = MarketplaceInstallPolicy.GetInitialMode(settings);
        MarketplaceFailureKind failure = MarketplaceFailureKind.None;

        if (mode == MarketplaceInstallMode.Website)
        {
            failure = await TryWebsiteInstallAsync(id);
            if (failure == MarketplaceFailureKind.None)
            {
                return;
            }
        }
        else
        {
            // 直接安装模式下也要确认是否属于下载源/自带市场问题，仅用于记录提示。
            failure = MarketplaceInstallPolicy.Classify(
                "ClassIsland 自带插件市场的安装路径不可用，使用网页插件市场下载源。");
        }

        if (!MarketplaceInstallPolicy.ShouldFallbackToDirect(settings, failure) &&
            mode != MarketplaceInstallMode.Direct)
        {
            StatusMessage = "安装未完成，且未确认是 ClassIsland 下载源或自带插件市场问题，已停止以防误操作。";
            Log(StatusMessage);
            return;
        }

        await DirectDownloadWithDependenciesAsync(id);
    }

    /// <summary>
    /// 直接安装前也检查依赖：有依赖时先弹选择窗口，勾选的依赖同样走网页下载流程；
    /// 依赖下载失败而主插件成功时会给出明确警告。
    /// </summary>
    private async Task DirectDownloadWithDependenciesAsync(string id)
    {
        try
        {
            DependencyInstallService? dependencyService = IAppHost.TryGetService<DependencyInstallService>();
            if (dependencyService != null && dependencyService.HasDependencies(id))
            {
                (bool confirmed, IReadOnlySet<string> selectedIds) =
                    await DependencySelectionWindow.ShowAsync(
                        DependencyGraph.Build(dependencyService.BuildCatalog(), id),
                        id,
                        DependencyInstallHooks.OpenPluginDetails);
                if (!confirmed)
                {
                    Log("用户取消了依赖选择窗口，安装未开始。");
                    return;
                }

                List<string> failed = [];
                foreach (string dependencyId in selectedIds)
                {
                    if (!await DirectDownloadAndInstallAsync(dependencyId, silent: true))
                    {
                        failed.Add(dependencyId);
                    }
                }

                if (failed.Count > 0)
                {
                    string detail = string.Join(", ", failed);
                    Log($"以下依赖下载失败：{detail}");
                    await ShowMissingDependencyWarningAsync(detail);
                }
            }
        }
        catch (Exception ex)
        {
            Log($"处理依赖下载失败：{ex.Message}");
        }

        await DirectDownloadAndInstallAsync(id);
    }

    private static async Task ShowMissingDependencyWarningAsync(string detail)
    {
        try
        {
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(async () =>
            {
                try
                {
                    await new ContentDialog
                    {
                        Title = "部分依赖下载失败",
                        Content = new Avalonia.Controls.TextBlock
                        {
                            Text = "以下依赖下载失败：" + detail + Environment.NewLine + Environment.NewLine +
                                   "警告：主插件仍会继续安装，但缺少这些依赖可能导致它无法正常加载或使用。" +
                                   "可以稍后在插件市场重新安装这些依赖。" + Environment.NewLine + Environment.NewLine +
                                   "免责声明：IslandKit 不对因缺少依赖导致的插件异常或数据损失负责。",
                            TextWrapping = Avalonia.Media.TextWrapping.Wrap
                        },
                        CloseButtonText = "知道了",
                        DefaultButton = ContentDialogButton.Close
                    }.ShowAsync();
                }
                catch (Exception ex)
                {
                    Console.WriteLine(LogPrefix + $"显示依赖失败提示失败：{ex.Message}");
                }
            });
        }
        catch
        {
            // UI 不可用时仅保留日志。
        }
    }

    /// <summary>
    /// 尝试网站自带的 ClassIsland 安装方式：检查内置市场是否能解析该插件并调用其下载流程。
    /// </summary>
    private async Task<MarketplaceFailureKind> TryWebsiteInstallAsync(string id)
    {
        try
        {
            IPluginMarketService? market = IAppHost.TryGetService<IPluginMarketService>();
            if (market == null)
            {
                return MarketplaceInstallPolicy.Classify("ClassIsland 自带插件市场服务不可用");
            }

            PluginIndexItem? item = market.ResolveMarketPlugin(id);
            if (item == null || string.IsNullOrWhiteSpace(item.DownloadUrl))
            {
                // 常见于 ClassIsland 官方下载源/内置插件市场索引为空或损坏。
                return MarketplaceInstallPolicy.Classify(
                    $"无法加载插件源：ClassIsland 自带插件市场未收录 {id}（index.v2.json / get.classisland.tech）");
            }

            // 交给 ClassIsland 自带的下载安装流程；它会校验 MD5 并放入插件包缓存，重启后自动安装。
            market.RequestDownloadPlugin(id);
            await Task.Delay(800);
            return MarketplaceFailureKind.None;
        }
        catch (Exception ex)
        {
            return MarketplaceInstallPolicy.ClassifyFromException(ex);
        }
    }

    private static async Task<bool> ShowDisclaimerAsync()
    {
        try
        {
            return Avalonia.Application.Current != null
                ? await ClassIsland.Core.Helpers.UI.ContentDialogHelper.ShowConfirmationDialog(
                    "安装插件前的警告",
                    "警告：插件以 ClassIsland 的身份运行，可以访问本机文件、网络与系统资源。" +
                    "请只安装您信任的插件。本功能由独立开源项目 ClassIsland Marketplace (ccipx.minisvc.com) 提供数据，" +
                    "IslandKit 与其作者不对插件内容、可用性、安全性或由此造成的任何损失负责。" +
                    Environment.NewLine + Environment.NewLine +
                    "安装后需要重启 ClassIsland 才会生效；重启会短暂关闭并重新打开应用。",
                    positiveText: "我已了解并继续",
                    negativeText: "取消")
                : false;
        }
        catch (Exception ex)
        {
            Console.WriteLine(LogPrefix + $"显示免责声明失败：{ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// 回退流程：在多个候选源之间测速，从最快的可用源下载 .cipx，
    /// 校验 MD5 后写入 ClassIsland 的插件包缓存，重启时由 ClassIsland 自动安装。
    /// 下载过程中显示下载源与进度弹窗，用户可取消。
    /// </summary>
    public async Task<bool> DirectDownloadAndInstallAsync(string id, IProgress<double>? progress = null, bool silent = false)
    {
        MarketplacePlugin? plugin = FindPlugin(id);
        if (plugin == null)
        {
            StatusMessage = $"网页插件源中没有找到插件「{id}」。";
            Log(StatusMessage);
            return false;
        }

        PluginPackageDownloader? downloader = IAppHost.TryGetService<PluginPackageDownloader>();
        if (downloader == null)
        {
            StatusMessage = "下载服务不可用，无法安装插件。";
            Log(StatusMessage);
            return false;
        }

        using DownloadProgressCenter.DownloadUiHandle? ui = DownloadProgressCenter.Instance.Add(
            id,
            string.IsNullOrWhiteSpace(plugin.Name) ? id : plugin.Name,
            () => { });
        CancellationTokenSource cancellation = new();
        byte[] package;
        try
        {
            package = await downloader.DownloadAsync(
                id,
                plugin.DownloadUrl,
                plugin.DownloadMd5,
                plugin.ChunkManifestPath,
                source => ui.SetSource("下载源：" + source),
                (value, status) =>
                {
                    if (!double.IsNaN(value) && value >= 0)
                    {
                        progress?.Report(value);
                    }

                    ui.SetProgress(value, status);
                },
                cancellation.Token);
        }
        catch (Exception ex)
        {
            StatusMessage = $"下载插件失败：{ex.Message}";
            Log(StatusMessage);
            return false;
        }
        finally
        {
            cancellation.Dispose();
            ui?.Dispose();
        }

        try
        {
            Directory.CreateDirectory(_packageRoot);
            string destination = Path.Combine(_packageRoot, id + ".cipx");
            string tmp = destination + ".tmp";
            await File.WriteAllBytesAsync(tmp, package);
            File.Move(tmp, destination, overwrite: true);
        }
        catch (Exception ex)
        {
            StatusMessage = $"写入插件安装包失败：{ex.Message}";
            Log(StatusMessage);
            return false;
        }

        progress?.Report(100);
        if (!silent)
        {
            StatusMessage = $"插件「{plugin.Name}」已下载并放入安装队列，重启 ClassIsland 后自动安装。";
            Log(StatusMessage);
            StateChanged?.Invoke(this, EventArgs.Empty);
            await OfferRestartAsync(plugin.Name);
        }
        else
        {
            Log($"依赖「{plugin.Name}」已下载并放入安装队列。");
        }
        return true;
    }

    /// <summary>安装完成后询问是否立即重启（重启由 ClassIsland 自身完成）。</summary>
    private static async Task OfferRestartAsync(string pluginName)
    {
        try
        {
            bool restart = await ClassIsland.Core.Helpers.UI.ContentDialogHelper.ShowConfirmationDialog(
                "安装完成，需要重启",
                $"插件「{pluginName}」已加入安装队列。重启 ClassIsland 后会自动完成安装。" +
                Environment.NewLine + Environment.NewLine +
                "警告：立即重启会关闭并重新打开 ClassIsland，当前未保存的编辑内容可能丢失。",
                positiveText: "立即重启",
                negativeText: "稍后自行重启");
            if (restart)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    try { ClassIsland.Core.AppBase.Current?.Restart(); }
                    catch (Exception ex) { Console.WriteLine(LogPrefix + $"重启失败：{ex.Message}"); }
                }, DispatcherPriority.Background);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine(LogPrefix + $"显示重启提示失败：{ex.Message}");
        }
    }

    /// <summary>打开网页插件市场（关于页）。</summary>
    public void OpenWebsite()
    {
        try
        {
            IUriNavigationService? navigation = IAppHost.TryGetService<IUriNavigationService>();
            if (navigation != null)
            {
                navigation.Navigate(new Uri(AboutUrl));
                return;
            }
        }
        catch (Exception ex)
        {
            Log($"通过 URI 导航打开网页失败：{ex.Message}");
        }

        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = AboutUrl,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Log($"打开网页插件市场失败：{ex.Message}");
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
            // Console 输出在某些启动方式下不可见，额外落盘便于排查。
            File.AppendAllText(Path.Combine(Path.GetDirectoryName(_store.FilePath)!, "Marketplace.log"),
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
        }
        catch
        {
            // 日志写入失败不影响功能。
        }
    }
}
