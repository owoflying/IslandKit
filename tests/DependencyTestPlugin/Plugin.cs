using ClassIsland.Core.Abstractions;
using ClassIsland.Core.Attributes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ClassIslandPlus.TestPlugins.DependencyTest;

/// <summary>
/// 仅用于测试 ClassIsland+ 功能 4（依赖选择窗口）的空插件。
/// 不实现任何功能；所有依赖都声明在 manifest.yml 中。
/// </summary>
[PluginEntrance]
public class Plugin : PluginBase
{
    public override void Initialize(HostBuilderContext context, IServiceCollection services)
    {
        // 故意留空。
    }
}
