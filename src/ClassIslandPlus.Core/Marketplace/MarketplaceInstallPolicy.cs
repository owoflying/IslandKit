namespace ClassIslandPlus.Core.Marketplace;

/// <summary>
/// 安装流程决策逻辑：什么情况下可以判定为「ClassIsland 下载源或自带插件市场问题」，
/// 从而允许从「网站自带的 ClassIsland 安装方式」回退到「网站下载并自动安装」。
///
/// 判定保持保守：只有明确与下载源/自带市场相关的失败才会回退，
/// 普通网络故障、用户取消、参数错误等一律不自动回退。
/// </summary>
public static class MarketplaceInstallPolicy
{
    private static readonly string[] SourceFailureMarkers =
    [
        "get.classisland.tech",
        "classisland/plugin/index.zip",
        "ClassIsland/PluginIndex",
        "无法加载插件源",
        "插件源刷新",
        "index.v2.json",
        "unsupported compression method",
        "官方插件源",
        "插件市场",
        "PluginIndex",
        "插件下载源"
    ];

    private static readonly string[] NonFallbackMarkers =
    [
        "取消",
        "cancelled",
        "canceled",
        "用户拒绝"
    ];

    /// <summary>根据设置决定首次尝试的安装方式。</summary>
    public static MarketplaceInstallMode GetInitialMode(MarketplaceSettings settings)
    {
        return settings.InstallMode switch
        {
            MarketplaceInstallMode.Website => MarketplaceInstallMode.Website,
            MarketplaceInstallMode.Direct => MarketplaceInstallMode.Direct,
            _ => MarketplaceInstallMode.Website
        };
    }

    /// <summary>
    /// 网站自带安装方式失败后，判断是否应该回退到「下载并自动安装」。
    /// </summary>
    /// <param name="settings">当前设置。</param>
    /// <param name="failure">失败分类。</param>
    public static bool ShouldFallbackToDirect(MarketplaceSettings settings, MarketplaceFailureKind failure)
    {
        return settings.InstallMode == MarketplaceInstallMode.Auto &&
               failure == MarketplaceFailureKind.SourceOrBuiltInMarket;
    }

    /// <summary>
    /// 从异常信息中判断失败原因。仅当明确属于下载源/自带插件市场问题时返回
    /// <see cref="MarketplaceFailureKind.SourceOrBuiltInMarket"/>。
    /// </summary>
    public static MarketplaceFailureKind Classify(string? errorMessage)
    {
        if (string.IsNullOrWhiteSpace(errorMessage))
        {
            return MarketplaceFailureKind.Other;
        }

        string text = errorMessage;
        bool hasSourceMarker = false;
        foreach (string marker in SourceFailureMarkers)
        {
            if (text.Contains(marker, StringComparison.OrdinalIgnoreCase))
            {
                hasSourceMarker = true;
                break;
            }
        }

        if (!hasSourceMarker)
        {
            return MarketplaceFailureKind.Other;
        }

        // 明确的取消/拒绝优先，但仍属于下载源故障时不自动回退。
        foreach (string marker in NonFallbackMarkers)
        {
            if (text.Contains(marker, StringComparison.OrdinalIgnoreCase))
            {
                return MarketplaceFailureKind.Other;
            }
        }

        return MarketplaceFailureKind.SourceOrBuiltInMarket;
    }

    /// <summary>
    /// 附加的保守判定：只有「网站自带安装流程确实返回了失败」且「错误信息命中下载源/自带市场特征」时才回退。
    /// </summary>
    public static MarketplaceFailureKind ClassifyFromException(Exception? exception)
    {
        if (exception == null)
        {
            return MarketplaceFailureKind.None;
        }

        List<string> messages = [];
        for (Exception? current = exception; current != null; current = current.InnerException)
        {
            messages.Add(current.Message);
        }

        return Classify(string.Join(" | ", messages));
    }
}
