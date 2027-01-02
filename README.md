# IslandKit

为 [ClassIsland](https://classisland.tech) 提供功能全面增强的插件。

> 本项目使用 **MIT 协议**（见 [LICENSE](LICENSE)）。

## 功能总览

| # | 功能 | 说明 |
| --- | --- | --- |
| 1 | **侧边栏管理** | 三态（显示 / 折叠 / 隐藏）管理设置侧边栏页面，按分组展示、搜索过滤、临时打开、恢复全部显示；本插件管理入口永远可见。 |
| 2 | **组件库增强**（可开关） | 组件搜索、按来源插件筛选、自定义文件夹与归类；桌面文件夹图标方块、组件「+」按钮插入到选中组件之后；补回旧版的蓝色插入竖杆指示器；作用于编辑模式抽屉和【组件】设置页。 |
| 3 | **插件市场增强**（可选启用） | 把 [ccipx.minisvc.com](https://ccipx.minisvc.com/about) 作为额外插件源与官方源合并；多下载源自动测速选最快、下载弹窗显示源与进度；仅在启用时生效。 |
| 4 | **依赖选择窗口** | 安装带依赖的插件时弹窗选择依赖，处理嵌套/循环/共享依赖、已安装去重、失败警告与详情页跳转；多源合并后的市场与原生市场均生效。 |
| 5 | **已安装插件文件夹**（可开关） | 参考组件库的桌面文件夹图标格子布局；在【插件】的「已安装」页签直接新建/重命名/删除文件夹、右键插件归类，无需预先选择。 |

插件只保留两个设置页面：【侧边栏管理】与【IslandKit】介绍/设置页（含插件市场增强设置）；
其余功能都整合在 ClassIsland 对应的原生界面中。

详细功能说明、免责声明与致谢见 [插件 README](src/ClassIslandPlus/README.md)。

## 项目结构

```
src/ClassIslandPlus.Core/      纯逻辑层（net8.0，不依赖 ClassIsland 运行时，可单测）
src/ClassIslandPlus/           插件层（net8.0-windows，Avalonia UI + Harmony 接入）
tests/ClassIslandPlus.Core.Tests/   xunit 单元测试（114 项）
tests/DependencyTestPlugin/    功能 4 的实例测试插件（空功能，含混合依赖图）
```

## 构建与测试

```powershell
dotnet build ClassIslandPlus.sln
dotnet test tests\ClassIslandPlus.Core.Tests\ClassIslandPlus.Core.Tests.csproj
```

生成 `.cipx` 安装包：

```powershell
dotnet build src\ClassIslandPlus\ClassIslandPlus.csproj -p:CreateCipx=true -p:PowershellBinaryName=powershell
```

输出位于 `src/ClassIslandPlus/cipx/ClassIslandPlus.cipx`（同时生成 `checksums.md`）。
若系统装有 PowerShell 7，可省略 `-p:PowershellBinaryName=powershell`。

## 兼容性

面向 ClassIsland 2.1.0.0（插件 SDK 2.1.0）开发。所有对 ClassIsland 内部的接入都通过
Harmony 前缀 / 反射完成，并遵循「找不到关键 API 就降级为不生效」的原则，不会修改
ClassIsland 本体文件，也不会因接口变化导致启动失败。详见插件 README 的「兼容性」章节。

## 第三方项目致谢

- [ClassIsland](https://github.com/ClassIsland/ClassIsland) —— 本插件所增强的主程序。
- [ClassIsland Marketplace](https://github.com/MINIOpenSource/classisland-marketplace)（GPL-3.0）——
  功能 3 使用的额外插件数据源与分块下载服务。本项目仅读取其公开页面的插件索引数据
  （该数据源自 ClassIsland 官方插件索引），并使用可识别的 User-Agent 礼貌访问；
  插件包来自各插件作者发布的地址，版权归各自作者所有。
- [Lib.Harmony](https://github.com/pardeike/Harmony)、[Avalonia](https://avaloniaui.net/)、
  [FluentAvalonia](https://github.com/amwx/FluentAvalonia) 等依赖库。

## 免责声明

插件以 ClassIsland 的身份运行，可以访问本机文件、网络与系统资源；请只安装您信任的插件。
本项目及其作者不对第三方插件的内容、可用性、安全性或由此造成的任何损失负责。
