namespace ClassIslandPlus.Core.Marketplace;

/// <summary>一次网页数据获取的结果来源。</summary>
public enum MarketplaceFetchSource
{
    /// <summary>来自本地缓存文件。</summary>
    Cache = 0,

    /// <summary>来自网络。</summary>
    Network = 1
}

/// <summary>
/// 弱网下的网页数据获取策略：先尝试轻量/缓存的页面，再退回首页；
/// 全部失败时允许使用上次成功保存的缓存。纯逻辑，便于单元测试。
/// </summary>
public static class MarketplaceFetchPolicy
{
    /// <summary>访问插件市场数据与下载资源时使用的 User-Agent，便于对方识别是本插件。</summary>
    public const string UserAgent = "IslandKit/1.0.0.0 (+https://github.com/owoflying/IslandKit)";

    /// <summary>建议的尝试次数（含首次）。</summary>
    public const int MaxAttempts = 3;

    /// <summary>建议的初始退避毫秒数，按 2 的幂递增。</summary>
    public const int BaseDelayMs = 400;

    /// <summary>
    /// 返回首页 HTML 的候选地址（按优先级）。轻量页面放在前面，
    /// 避免弱网下每次都下载体积很大的首页。
    /// </summary>
    public static IReadOnlyList<string> GetIndexPageUrls(string siteRoot, string? cacheBuster = null)
    {
        string root = siteRoot.TrimEnd('/');
        // 首页本身内嵌了完整插件索引，是唯一可靠的数据源；
        // 附带时间参数可绕过 CDN 的陈旧缓存。
        string query = string.IsNullOrEmpty(cacheBuster) ? "" : "?time=" + cacheBuster;
        return [$"{root}/{query}"];
    }

    /// <summary>计算第 <paramref name="attempt"/> 次重试（从 0 开始）的等待毫秒数。</summary>
    public static int GetRetryDelayMs(int attempt)
    {
        if (attempt < 0)
        {
            return 0;
        }

        // 上限 5 秒，避免异常情况下无限等待。
        return Math.Min(BaseDelayMs * (1 << Math.Min(attempt, 4)), 5000);
    }

    /// <summary>判断网络失败后是否应继续重试。</summary>
    public static bool ShouldRetry(int attempt, bool isCancellation, bool hasCache)
    {
        if (isCancellation)
        {
            return false;
        }

        return attempt + 1 < MaxAttempts;
    }

    /// <summary>
    /// 决定最终使用的数据来源：网络成功用网络结果；网络失败但有缓存时用缓存。
    /// </summary>
    public static MarketplaceFetchSource? ResolveSource(bool networkSuccess, bool hasCache)
    {
        if (networkSuccess)
        {
            return MarketplaceFetchSource.Network;
        }

        return hasCache ? MarketplaceFetchSource.Cache : null;
    }

    /// <summary>
    /// 从多个候选页面内容里选出第一个能解析出插件数据的载荷。
    /// </summary>
    public static string? SelectUsablePayload(IEnumerable<string> htmlPages)
    {
        foreach (string html in htmlPages)
        {
            string payload = MarketplacePayloadParser.ExtractNextFPayload(html);
            if (MarketplacePayloadParser.ParsePlugins(payload).Count > 0)
            {
                return payload;
            }
        }

        return null;
    }
}
