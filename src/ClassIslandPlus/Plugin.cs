using System.IO;
using ClassIsland.Core.Abstractions;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Extensions.Registry;
using ClassIslandPlus.ComponentLibrary;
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
    }
}
