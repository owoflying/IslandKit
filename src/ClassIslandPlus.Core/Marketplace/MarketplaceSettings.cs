namespace ClassIslandPlus.Core.Marketplace;

/// <summary>
/// 插件市场增强设置。与 ClassIsland 运行时无关，便于单元测试和未来版本迁移。
/// </summary>
public sealed class MarketplaceSettings
{
    /// <summary>当前配置结构版本。</summary>
    public int SchemaVersion { get; set; } = 1;

    /// <summary>是否启用「网页插件源增强」（把 ccipx 注册为额外插件源并测速下载）。默认关闭，由用户主动启用。</summary>
    public bool Enabled { get; set; }

    /// <summary>安装方式。</summary>
    public MarketplaceInstallMode InstallMode { get; set; } = MarketplaceInstallMode.Auto;

    /// <summary>用户是否已阅读并接受免责声明。首次启用安装前需要确认。</summary>
    public bool DisclaimerAccepted { get; set; }
}

/// <summary>插件安装方式。</summary>
public enum MarketplaceInstallMode
{
    /// <summary>自动：优先使用网站自带的 ClassIsland 安装方式，失败且确认是下载源/自带市场问题时改为下载并自动安装。</summary>
    Auto = 0,

    /// <summary>仅使用网站自带的 ClassIsland 安装方式。</summary>
    Website = 1,

    /// <summary>直接从网站下载并自动安装。</summary>
    Direct = 2
}
