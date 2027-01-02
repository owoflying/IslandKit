using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using ClassIsland.Shared;
using ClassIslandPlus.Core.Marketplace;
using Microsoft.Extensions.Logging;

namespace ClassIslandPlus.Marketplace;

/// <summary>
/// 插件包下载器：在多个候选下载源（ccipx 分块通道、GitHub 直链与各镜像）之间测速，
/// 从最快的可用源下载，失败时按速度顺序回退；支持取消与进度回调。
/// 下载后校验 MD5，确保插件包完整可信。不直接写 ClassIsland 的界面，只通过回调汇报进度。
/// </summary>
public sealed class PluginPackageDownloader
{
    private const string LogPrefix = "[IslandKit] ";
    private const int ProbeBytes = 64 * 1024;
    private const int ProbeTimeoutMs = 6000;
    private const int MaxChunkConcurrency = 4;

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(60) };
    private readonly string _logPath;
    private readonly object _logGate = new();
    private ILogger? _logger;

    public PluginPackageDownloader(string configDirectory)
    {
        _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", MarketplaceFetchPolicy.UserAgent);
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

    /// <summary>
    /// 从最快的可用下载源下载插件包并校验 MD5。
    /// </summary>
    /// <param name="pluginId">插件 ID，用于日志。</param>
    /// <param name="downloadUrl">插件原始下载地址，可为空。</param>
    /// <param name="expectedMd5">期望的插件包 MD5，可为空。</param>
    /// <param name="chunkManifestPath">ccipx 分块清单路径，可为空。</param>
    /// <param name="onSource">选源或切换下载源时的回调（显示下载源名称）。</param>
    /// <param name="onProgress">进度回调（0-100，可能为 -1 表示未知总大小；第二个参数为状态文本）。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    public async Task<byte[]> DownloadAsync(
        string pluginId,
        string? downloadUrl,
        string? expectedMd5,
        string? chunkManifestPath,
        Action<string>? onSource = null,
        Action<double, string?>? onProgress = null,
        CancellationToken cancellationToken = default)
    {
        IReadOnlyList<DownloadCandidate> candidates = DownloadSourcePolicy.BuildCandidates(
            MarketplaceService.SiteRoot, chunkManifestPath, downloadUrl);
        if (candidates.Count == 0)
        {
            throw new InvalidOperationException("没有可用的下载源。");
        }

        Log($"{pluginId}：共 {candidates.Count} 个候选下载源，开始测速选源。");
        IReadOnlyList<DownloadProbeResult> probes = await ProbeAllAsync(candidates, cancellationToken);
        IReadOnlyList<DownloadCandidate> ordered = DownloadSourcePolicy.OrderCandidates(candidates, probes);
        if (probes.Count > 0 && probes.All(x => !x.Succeeded))
        {
            Log($"{pluginId}：所有候选源测速均失败，仍按原顺序尝试。");
        }

        Exception? lastError = null;
        foreach (DownloadCandidate candidate in ordered)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                onSource?.Invoke(candidate.Label);
                Log($"{pluginId}：尝试从「{candidate.Label}」下载。");
                byte[] package = await DownloadFromCandidateAsync(candidate, onProgress, cancellationToken);
                if (!string.IsNullOrWhiteSpace(expectedMd5) &&
                    !string.Equals(ComputeMd5(package), expectedMd5, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException("插件包 MD5 校验失败，文件可能被篡改或下载不完整。");
                }

                onProgress?.Invoke(100, "下载完成，正在校验");
                Log($"{pluginId}：已从「{candidate.Label}」下载成功（{package.Length} 字节）。");
                return package;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                lastError = ex;
                Log($"{pluginId}：从「{candidate.Label}」下载失败：{ex.Message}");
            }
        }

        throw new InvalidOperationException(
            $"所有下载源均不可用：{lastError?.Message ?? "未知错误"}", lastError);
    }

    private async Task<IReadOnlyList<DownloadProbeResult>> ProbeAllAsync(
        IReadOnlyList<DownloadCandidate> candidates,
        CancellationToken cancellationToken)
    {
        Task<DownloadProbeResult>[] tasks = candidates
            .Select(candidate => ProbeAsync(candidate, cancellationToken))
            .ToArray();
        return await Task.WhenAll(tasks);
    }

    private async Task<DownloadProbeResult> ProbeAsync(DownloadCandidate candidate, CancellationToken cancellationToken)
    {
        Stopwatch stopwatch = Stopwatch.StartNew();
        try
        {
            using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(ProbeTimeoutMs);
            string targetUrl = candidate.Url;
            if (candidate.Kind == DownloadSourceKind.ChunkChannel)
            {
                string manifestJson = await GetStringAsync(candidate.Url, timeout.Token);
                MarketplaceChunkManifest? manifest = MarketplacePayloadParser.ParseChunkManifest(manifestJson);
                if (manifest == null || manifest.Chunks.Count == 0)
                {
                    return new DownloadProbeResult(candidate, false, 0, stopwatch.Elapsed.TotalMilliseconds,
                        "分块清单无效");
                }

                IReadOnlyList<string> urls = MarketplacePayloadParser.ResolveChunkUrls(
                    MarketplaceService.SiteRoot, candidate.Url, manifest.Chunks);
                targetUrl = urls[0];
            }

            long bytes = await ProbeDownloadAsync(targetUrl, timeout.Token);
            return new DownloadProbeResult(candidate, bytes > 0, bytes, stopwatch.Elapsed.TotalMilliseconds);
        }
        catch (Exception ex)
        {
            return new DownloadProbeResult(candidate, false, 0, stopwatch.Elapsed.TotalMilliseconds, ex.Message);
        }
    }

    private async Task<long> ProbeDownloadAsync(string url, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, url);
        request.Headers.Range = new RangeHeaderValue(0, ProbeBytes - 1);
        using HttpResponseMessage response = await _http.SendAsync(
            request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"HTTP {(int)response.StatusCode}");
        }

        await using Stream stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        byte[] buffer = new byte[ProbeBytes];
        int total = 0;
        while (total < buffer.Length)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(total, buffer.Length - total), cancellationToken);
            if (read <= 0)
            {
                break;
            }

            total += read;
        }

        return total;
    }

    private async Task<string> GetStringAsync(string url, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, url);
        using HttpResponseMessage response = await _http.SendAsync(
            request, HttpCompletionOption.ResponseContentRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(cancellationToken);
    }

    private async Task<byte[]> DownloadFromCandidateAsync(
        DownloadCandidate candidate,
        Action<double, string?>? onProgress,
        CancellationToken cancellationToken)
    {
        if (candidate.Kind == DownloadSourceKind.ChunkChannel)
        {
            return await DownloadByChunksAsync(candidate.Url, onProgress, cancellationToken);
        }

        return await DownloadDirectAsync(candidate.Url, onProgress, cancellationToken);
    }

    private async Task<byte[]> DownloadDirectAsync(
        string url,
        Action<double, string?>? onProgress,
        CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, url);
        using HttpResponseMessage response = await _http.SendAsync(
            request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"HTTP {(int)response.StatusCode}");
        }

        long? total = response.Content.Headers.ContentLength;
        await using Stream stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using MemoryStream memory = new();
        byte[] buffer = new byte[81920];
        long received = 0;
        int lastReported = -1;
        while (true)
        {
            int read = await stream.ReadAsync(buffer, cancellationToken);
            if (read <= 0)
            {
                break;
            }

            memory.Write(buffer, 0, read);
            received += read;
            double percent = total is > 0 ? received * 100.0 / total.Value : -1;
            int rounded = (int)percent;
            if (rounded != lastReported)
            {
                lastReported = rounded;
                onProgress?.Invoke(percent, total is > 0
                    ? $"{FormatSize(received)} / {FormatSize(total.Value)}"
                    : FormatSize(received));
            }
        }

        return memory.ToArray();
    }

    private async Task<byte[]> DownloadByChunksAsync(
        string manifestUrl,
        Action<double, string?>? onProgress,
        CancellationToken cancellationToken)
    {
        string json = await GetStringAsync(manifestUrl, cancellationToken);
        MarketplaceChunkManifest? manifest = MarketplacePayloadParser.ParseChunkManifest(json);
        if (manifest == null)
        {
            throw new InvalidDataException("网页市场的分块下载清单无效。");
        }

        IReadOnlyList<string> urls = MarketplacePayloadParser.ResolveChunkUrls(
            MarketplaceService.SiteRoot, manifestUrl, manifest.Chunks);
        if (urls.Count == 0)
        {
            throw new InvalidDataException("分块下载清单中没有分块。");
        }

        byte[][] buffers = new byte[urls.Count][];
        int completed = 0;
        int lastReported = -1;
        using SemaphoreSlim semaphore = new(MaxChunkConcurrency);
        Task[] workers = urls.Select(async (url, index) =>
        {
            await semaphore.WaitAsync(cancellationToken);
            try
            {
                byte[] bytes = await GetBytesWithRetryAsync(url, cancellationToken);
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
                double percent = (double)done / urls.Count * 100;
                int rounded = (int)percent;
                if (rounded != lastReported)
                {
                    lastReported = rounded;
                    onProgress?.Invoke(percent, $"已完成分块 {done} / {urls.Count}");
                }

                semaphore.Release();
            }
        }).ToArray();

        await Task.WhenAll(workers);

        int total = buffers.Sum(x => x.Length);
        if (manifest.TotalSize > 0 && total != manifest.TotalSize)
        {
            throw new InvalidDataException($"下载大小 {total} 与清单记录 {manifest.TotalSize} 不一致。");
        }

        byte[] result = new byte[total];
        int offset = 0;
        foreach (byte[] buffer in buffers)
        {
            Buffer.BlockCopy(buffer, 0, result, offset, buffer.Length);
            offset += buffer.Length;
        }

        if (!string.IsNullOrWhiteSpace(manifest.Md5) &&
            !string.Equals(ComputeMd5(result), manifest.Md5, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("合并后的插件包 MD5 校验失败。");
        }

        return result;
    }

    private async Task<byte[]> GetBytesWithRetryAsync(string url, CancellationToken cancellationToken)
    {
        for (int attempt = 0; attempt < MarketplaceFetchPolicy.MaxAttempts; attempt++)
        {
            try
            {
                using HttpRequestMessage request = new(HttpMethod.Get, url);
                using HttpResponseMessage response = await _http.SendAsync(
                    request, HttpCompletionOption.ResponseContentRead, cancellationToken);
                if (!response.IsSuccessStatusCode)
                {
                    throw new HttpRequestException($"HTTP {(int)response.StatusCode}");
                }

                return await response.Content.ReadAsByteArrayAsync(cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
            {
                if (!MarketplaceFetchPolicy.ShouldRetry(attempt, false, false))
                {
                    throw;
                }

                await Task.Delay(MarketplaceFetchPolicy.GetRetryDelayMs(attempt), cancellationToken);
            }
        }

        throw new HttpRequestException("分块下载重试失败。");
    }

    private static string FormatSize(long bytes)
    {
        if (bytes < 1024)
        {
            return $"{bytes} B";
        }

        if (bytes < 1024 * 1024)
        {
            return $"{bytes / 1024.0:0.0} KB";
        }

        return $"{bytes / (1024.0 * 1024.0):0.00} MB";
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

            lock (_logGate)
            {
                File.AppendAllText(_logPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [下载] {message}{Environment.NewLine}");
            }
        }
        catch
        {
            // 日志写入失败不影响下载。
        }
    }
}
