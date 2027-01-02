using System.IO;
using ClassIsland.Core.Abstractions;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Extensions.Registry;
using ClassIslandPlus.ComponentLibrary;
using ClassIslandPlus.Dependencies;
using ClassIslandPlus.Marketplace;
using ClassIslandPlus.PluginFolders;
using ClassIslandPlus.Sidebar;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ClassIslandPlus;

[PluginEntrance]
public class Plugin : PluginBase
{
    public override void Initialize(HostBuilderContext context, IServiceCollection services)
    {
        string configFolder = PluginConfigFolder;
        if (string.IsNullOrWhiteSpace(configFolder))
        {
            configFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ClassIsland",
                "Config",
                "Plugins",
                "classislandplus");
        }

        Directory.CreateDirectory(configFolder);

        // 侧边栏管理。
        SidebarService sidebar = new(configFolder);
        services.AddSingleton(sidebar);
        services.AddSettingsPage<SidebarSettingsPage>();

        // 组件库增强：搜索、按插件筛选、文件夹归类。
        ComponentLibraryService componentLibrary = new(configFolder);
        services.AddSingleton(componentLibrary);
        services.AddSettingsPage<ComponentLibrarySettingsPage>();

        // 尽早挂钩，保证设置窗口第一次构建导航时就能应用隐藏/折叠设置。
        sidebar.InstallPatch();
        sidebar.ApplyToRegistry();

        ComponentLibraryHooks.Install(componentLibrary);

        // 已安装插件文件夹：自定义文件夹、归类，并在【插件】的「已安装」页签里按文件夹筛选。
        InstalledPluginFolderService pluginFolders = new(configFolder);
        services.AddSingleton(pluginFolders);
        services.AddSettingsPage<InstalledPluginFoldersSettingsPage>();
        InstalledPluginFolderHooks.Install(pluginFolders);

        // 插件市场增强：可选启用，把 ccipx 网页市场注册为额外插件源，与官方源合并。
        MarketplaceService marketplace = new(configFolder);
        services.AddSingleton(marketplace);
        services.AddSettingsPage<MarketplaceSettingsPage>();

        // 多下载源测速、下载弹窗：拦截内置插件市场的下载请求，从最快的可用源下载。
        PluginPackageDownloader packageDownloader = new(configFolder);
        services.AddSingleton(packageDownloader);
        MarketplaceDownloadService marketplaceDownload = new(configFolder, packageDownloader);
        services.AddSingleton(marketplaceDownload);
        marketplaceDownload.Install();

        // 插件依赖选择窗口：拦截内置插件市场的安装命令，替换过/原生的市场都能生效。
        DependencyInstallService dependencies = new(
            Path.Combine(ClassIsland.Core.CommonDirectories.AppCacheFolderPath, "PluginPackages"));
        services.AddSingleton(dependencies);
        DependencyInstallHooks.Install(dependencies);

        // URI 导航服务要等 Host 构建好后才能取得，因此延后到应用启动完成时安装。
        // 通过 IHostApplicationLifetime 注册，避免依赖 AppBase.Current 在插件初始化阶段的可用性。
        services.AddSingleton<Microsoft.Extensions.Hosting.IHostedService>(_ =>
            new MarketplaceStartupTask(marketplace));
    }
}

/// <summary>在 Host 启动完成后安装插件市场增强。</summary>
internal sealed class MarketplaceStartupTask : Microsoft.Extensions.Hosting.IHostedService
{
    private readonly MarketplaceService _service;

    public MarketplaceStartupTask(MarketplaceService service)
    {
        _service = service;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            _service.Install();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[IslandKit] 安装插件市场增强失败：{ex.Message}");
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
