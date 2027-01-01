using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Enums.SettingsWindow;
using ClassIslandPlus.Core.Sidebar;

namespace ClassIslandPlus.ComponentLibrary;

/// <summary>
/// 组件库的独立管理页面：用于自定义文件夹、给组件归类，并查看来源插件筛选效果。
/// 实际使用组件库的地方（编辑模式抽屉、【组件】设置页）也会应用同样的设置。
/// </summary>
[Group(SidebarPolicy.GeneralGroupId)]
[SettingsPageInfo(
    OwnPageId,
    "组件库管理",
    "\ue8b7",
    "\ue8b7",
    SettingsPageCategory.External)]
public partial class ComponentLibrarySettingsPage : SettingsPageBase
{
    /// <summary>本页在侧边栏中的页面 ID。</summary>
    public const string OwnPageId = "classislandplus.componentlibrary";

    public ComponentLibrarySettingsPage(ComponentLibraryService service)
    {
        InitializeComponent();
        LibraryView.Attach(service);
    }
}
