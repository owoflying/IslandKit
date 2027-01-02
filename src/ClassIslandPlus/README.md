# IslandKit

为 ClassIsland 提供功能增强的插件。项目以 MIT 协议开源。

插件只保留两个设置页面：【侧边栏管理】（在【通用】分组，唯一受保护）与【IslandKit】介绍/设置页；
其余功能都直接整合在 ClassIsland 对应的原生界面中。

## 当前功能

### 1. 侧边栏管理

在【应用设置】→【通用】→【侧边栏管理】中，可以管理 ClassIsland 设置侧边栏里的各个页面。

- **三态管理**：每个页面都可以设为「显示」「折叠」或「隐藏」。
  - 「显示」：照常在侧边栏中显示。
  - 「折叠」：页面保留，统一归入侧边栏最底部的「折叠」分组。
  - 「隐藏」：从侧边栏移除该入口，但页面不会被注销。
- **设置页面按分组展示**：管理页按 ClassIsland 原有的分组（如【通用】、【主界面】）展示各页面，支持搜索过滤、重新读取列表、一键恢复全部显示，并统计显示/折叠/隐藏数量。
- 只有本插件的【侧边栏管理】入口固定在【通用】分组中，且无法被隐藏或折叠，因此隐藏任何页面都不会导致无法恢复；其它页面（包括【IslandKit】介绍页）都可以被显示、折叠、隐藏和临时打开。
- 被隐藏的页面仍可通过 URI 或内部链接访问；管理页为每个页面提供「临时打开」按钮，打开时保留返回栈，不会改变它的显示状态。
- 设置保存在插件配置目录的 `Sidebar.json`（当前 SchemaVersion 2），配置损坏时备份为 `.corrupt` 并回退为全部显示。
- 兼容旧版配置：SchemaVersion 1 的 `HiddenPageIds` 会自动迁移为三态格式。

### 2. 组件库增强

在实际使用组件库的两处界面（主界面编辑模式的“组件库”抽屉、【设置】→【组件】中的“组件库”页签）中：

- **启用开关**：在【应用设置】→【IslandKit】介绍/设置页里可一键开关组件库增强，默认开启；关闭后重新打开相应界面即恢复 ClassIsland 原生组件库。
- **顶部两个小按钮**：「搜索」与「新建文件夹」点击后弹窗输入，另有来源插件筛选下拉；不再占用长条输入行。
- **搜索组件**：按组件名称、描述、GUID 或来源插件名搜索，实时过滤。
- **按插件筛选**：下拉框列出所有提供组件的来源插件（ClassIsland 内置组件单独作为“ClassIsland 内置”），可只看某个插件的组件。
- **文件夹分类**：
  - 未手动归类的组件默认按来源插件自动分文件夹。
  - 每个文件夹是一个**单个图标方块**（桌面文件夹图形在左、名称与数量在右），点击打开显示其中的组件，右键可重命名/删除自定义文件夹。
  - 组件也是单个图标方块（图标在左、名称在右、说明在右下），**左侧「+」按钮点击直接把组件添加到当前选中组件的后面**（未选中时追加到末尾）；文件夹没有这个按钮。
  - 右键组件可在“归类到文件夹”菜单里把它归到某个文件夹，或恢复“按插件自动归类”。
  - 删除文件夹不会删除组件，其中的组件会恢复按插件自动归类。
- **整个图标方块都是拖拽判定区**：支持把组件拖到主界面（复用 ClassIsland 自己的组件拖放逻辑），拖动时预览只显示组件图标和名称。
- **组件添加指示器**（补回旧版功能）：拖动组件库组件到主界面组件栏时，会插入的两个组件之间会亮起一根蓝色竖杆，表明松手后组件会插入到那里；松手或结束拖动后立即消失。编辑模式与【组件】设置页两条拖放路径都支持。跟随鼠标的「+ 添加」胶囊由 ClassIsland 自带拖拽预览负责。
- 文件夹与开关设置保存在插件配置目录的 `ComponentLibrary.json`，配置损坏时备份为 `.corrupt` 并回退默认值。

### 3. 插件市场增强（可选启用）

在【应用设置】→【IslandKit】介绍/设置页中启用后，把网页插件市场 <https://ccipx.minisvc.com/about> 注册为**额外的插件源**，与 ClassIsland 官方插件源一起合并显示：

- **默认关闭**，需要用户主动开启；关闭后只使用官方插件源。官方源始终保持启用，不会被替换或覆盖。
- **多源合并**：网页源写成 ClassIsland 标准的 `PluginsIndex/classislandplus.ccipx/index.v2.json`，通过 Harmony 把它加入 ClassIsland 自己的插件源列表（`GetIndexInfos`），由 `LoadPluginSource` 合并多个源；同一插件以官方源为准，网页源只补充官方源没有的插件。之后仍由 ClassIsland 自己的设置页渲染，因此界面与未来版本保持一致。
- 数据源来自网页市场首页公开内嵌的插件索引（68+ 个插件，含版本、描述、下载量、MD5 与依赖信息）。
- **弱网稳健性**：数据获取与网页端的缓存思路对齐——网络请求带重试与指数退避，失败时回退到上次成功缓存的首页；网站已缓存的图标与 README 会异步下载到 `Cache/ClassIslandPlus/` 并在索引中指向本地文件，因此网络不稳定时插件名、图标与详情页仍可正常显示，不再依赖 GitHub raw 或远程 README。
- **礼貌访问**：所有 HTTP 请求带可识别的 User-Agent `IslandKit/1.0.0.0 (+https://github.com/owoflying/IslandKit)`。
- **安装方式**可选「自动（推荐）」「仅网站自带的 ClassIsland 安装方式」「网站下载并自动安装」。
  - 自动模式默认使用网站自带的安装方式；**只有确认失败原因是 ClassIsland 下载源或自带插件市场问题时**，才回退为从网站下载并自动安装。其它原因（网络故障、用户取消等）不会自动回退。
  - 回退安装会先测速再选择最快的下载源；最终校验整包 MD5 后写入 `Cache/PluginPackages/{id}.cipx`，重启 ClassIsland 时由它自己完成安装。
  - **下载时自动测速选源**：ClassIsland 内置市场（含「更新全部插件」）的 `RequestDownloadPlugin` 默认走 GitHub releases 直链，弱网/国内网络下经常失败。启用增强后拦截该请求，在「ccipx 网页市场分块通道」「插件原始地址」「GitHub 镜像」多个候选源之间并发测速（各取 64KB 采样），从最快的可用源下载，失败按速度顺序回退；复用 ClassIsland 自己的下载进度、重启标志与插件包缓存，原生界面与重启安装流程不变。
  - **下载弹窗**：下载时弹出窗口显示当前插件、正在使用的下载源与实时进度（分块显示已完成数量，直链显示已下载/总大小），可点击「取消下载」取消；多个插件同时下载时汇总在同一弹窗里逐项显示。
  - **该下载增强只在启用「插件市场增强」时生效，使用原生插件市场时完全不干预其下载行为。**
- 首次安装会弹出**免责声明与警告**：插件以 ClassIsland 身份运行、可访问本机资源；IslandKit 与网页市场项目不对插件内容、安全性或由此造成的损失负责；安装需重启，立即重启会短暂关闭应用。
- **致谢与来源**：感谢 [MINIOpenSource / ClassIsland Marketplace](https://github.com/MINIOpenSource/classisland-marketplace)（GPL-3.0）提供网页插件市场与分块下载服务。插件包来自各插件作者发布的地址，版权归各自作者所有。
- 设置保存在 `Marketplace.json`（SchemaVersion 1），损坏时备份为 `.corrupt` 并恢复默认；运行日志见同目录的 `Marketplace.log`。

### 4. 插件依赖选择窗口

通过 Harmony 拦截 ClassIsland 内置插件市场的安装命令，因此**多源合并后的市场和原生插件市场都能生效**：

- 安装带依赖的插件时弹出选择窗口，列出全部依赖（支持依赖的依赖，自动处理循环依赖与超深依赖链）。
- **必选依赖**（未安装）默认勾选；取消勾选仍可继续安装，但会弹出「主插件可能无法使用」的警告。
- **可选依赖**可以选择下载，但默认不勾选，不勾选也没有警告。
- **已安装的依赖**不默认勾选、不警告、不重复下载，也不会再展开它的依赖。
- 已在下载队列或已存在安装包的插件同样不会重复下载。
- 每一行都可以点「详情」切换到该插件的正常详情页；点击后选择窗口会关闭并跳转。
- 下载按「深层依赖优先、主插件最后」的顺序进行；主插件下载成功但依赖失败时，会明确提示缺少的依赖并给出免责声明警告。
- 没有依赖的插件完全交回 ClassIsland 原生安装流程，不干扰其系统兼容性检查。

### 5. 已安装插件文件夹

参考组件库的布局，在【设置】→【插件】的「已安装」页签里提供桌面文件夹图标格子视图：

- **开关**：在【应用设置】→【IslandKit】介绍/设置页里可一键开关，默认开启；关闭后重新打开【插件】设置页即恢复原生界面。
- **顶部两个小按钮**：「搜索」与「新建文件夹」点击后弹窗输入，不占用长条输入行。
- 每个文件夹是一个**单个图标方块**（桌面文件夹图形在左、名称与插件数在右）；自定义文件夹方块上直接有「重命名」「删除」按钮，右键也有菜单，**不需要先选择文件夹**。
- 点击文件夹打开其中的插件格子；右键任一插件即可直接选择目标文件夹完成归类，或改为「未分类」，**不需要先选择插件**。
- 「未分类」作为固定文件夹排在最后；删除文件夹不会卸载插件，其中的插件恢复为未分类。
- 设置保存在插件配置目录的 `PluginFolders.json`（SchemaVersion 1），损坏时备份为 `.corrupt` 并回退默认设置；运行日志见同目录 `PluginFolders.log`。

## 兼容性

- 面向 ClassIsland 2.1.0.0 开发，插件 API 版本 2.1.0.0。
- 隐藏/折叠通过反射修改 `SettingsPageInfo` 的 `HideDefault` 与 `GroupId` 实现，不注销页面。未来版本若侧边栏机制变化，会降级为不生效，而不会导致应用崩溃。
- 组件库增强通过 Harmony 在 `EditModeView.OpenComponentsLibDrawer` 与 `ComponentsSettingsPage` 的构造后替换这两个界面的组件库内容，并受 IslandKit 设置页的开关控制；找不到对应方法时会跳过增强并记录日志，不影响 ClassIsland 与插件其余功能。图标方块与拖拽均复用 ClassIsland 自带的 `AdvancedManagedContextDragBehavior`，拖拽判定覆盖整个方块。
- 组件添加指示器通过 Harmony 给两套 `...DropHandler.Validate` 加后置补丁，按原生 `GetTargetIndex` 相同的规则计算插入边界，蓝杆直接作为目标 `ListBoxItem` 的 Adorner 贴左/右边缘，不会画进组件内部；`Drop`/`Execute`/`DragEnded` 与超时机制保证松手即隐藏。找不到关键 API 时降级为不生效。
- 插件市场增强通过 Harmony 前缀接管 `PluginMarketService.RefreshPluginSourceAsync`（刷新网页源后仍会调用原生刷新官方源），并用后置补丁把网页源加入 `GetIndexInfos()`；只写标准 `index.v2.json`（包含插件依赖信息），不修改 ClassIsland 的界面与文件；找不到关键 API 或未来接口变化时降级为不生效并记录日志。网站自带安装路径 `classisland://app/plugin/install` 若未来由 ClassIsland 内置，则直接复用自带流程。
- 下载增强拦截的是 `PluginMarketService.RequestDownloadPlugin(string)`；测速选源、下载弹窗与原生下载进度对象解耦，未来接口变化时交回原生流程，不影响安装。
- 所有网络请求统一带可识别的 User-Agent，便于网页市场项目方识别与统计。
- 依赖选择窗口拦截的是 `PluginsSettingsPage.InstallPlugin(string)` 安装命令本身；未来若该方法更名，会跳过增强，安装仍按原生流程进行。
- 已安装插件文件夹通过 Harmony 在 `PluginsSettingsPage` 构造后把文件夹图标格子视图插入「已安装」页签的搜索栏区域，并受 IslandKit 设置页的开关控制；不修改 ClassIsland 的 ViewModel 或数据，找不到关键控件时降级为不生效。
- 侧边栏重建后，选中项的恢复会等待菜单项完成实体化，避免 FluentAvalonia `NavigationView` 选择指示器自投递循环造成界面无响应。

## 构建与测试

```powershell
dotnet build ClassIslandPlus.sln
dotnet test tests\ClassIslandPlus.Core.Tests\ClassIslandPlus.Core.Tests.csproj
```

生成 `.cipx` 安装包：

```powershell
dotnet build src\ClassIslandPlus\ClassIslandPlus.csproj -p:CreateCipx=true
```

若系统未安装 PowerShell 7（`pwsh`），可改用 Windows 自带的 Windows PowerShell：

```powershell
dotnet build src\ClassIslandPlus\ClassIslandPlus.csproj -p:CreateCipx=true -p:PowershellBinaryName=powershell
```
