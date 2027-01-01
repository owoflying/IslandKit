# ClassIsland+

为 ClassIsland 提供功能增强的插件。

## 当前功能

### 1. 侧边栏管理

在【应用设置】→【通用】→【侧边栏管理】中，可以管理 ClassIsland 设置侧边栏里的各个页面。

- **三态管理**：每个页面都可以设为「显示」「折叠」或「隐藏」。
  - 「显示」：照常在侧边栏中显示。
  - 「折叠」：页面保留，统一归入侧边栏最底部的「折叠」分组。
  - 「隐藏」：从侧边栏移除该入口，但页面不会被注销。
- **设置页面按分组展示**：管理页按 ClassIsland 原有的分组（如【通用】、【主界面】）展示各页面，支持搜索过滤、重新读取列表、一键恢复全部显示，并统计显示/折叠/隐藏数量。
- 本插件的【侧边栏管理】入口固定在【通用】分组中，且无法被隐藏或折叠，因此隐藏任何页面都不会导致无法恢复。
- 被隐藏的页面仍可通过 URI 或内部链接访问；管理页为每个页面提供「临时打开」按钮，打开时保留返回栈，不会改变它的显示状态。
- 设置保存在插件配置目录的 `Sidebar.json`（当前 SchemaVersion 2），配置损坏时备份为 `.corrupt` 并回退为全部显示。
- 兼容旧版配置：SchemaVersion 1 的 `HiddenPageIds` 会自动迁移为三态格式。

### 2. 组件库增强

在【应用设置】→【通用】→【组件库管理】中，以及实际使用组件库的两处界面（主界面编辑模式的“组件库”抽屉、【设置】→【组件】中的“组件库”页签）中：

- **搜索组件**：按组件名称、描述、GUID 或来源插件名搜索，实时过滤。
- **按插件筛选**：下拉框列出所有提供组件的来源插件（ClassIsland 内置组件单独作为“ClassIsland 内置”），可只看某个插件的组件。
- **文件夹分类**：
  - 未手动归类的组件默认按来源插件自动分文件夹。
  - 可新建自定义文件夹、重命名、删除；点组件上的“更多”按钮或右键组件，在“归类到文件夹”菜单里把组件归到某个文件夹，或恢复“按插件自动归类”。
  - 删除文件夹不会删除组件，其中的组件会恢复按插件自动归类。
- 支持把组件拖到主界面（拖拽复用 ClassIsland 自己的组件拖放逻辑），拖动时预览只显示组件图标和名称。
- 界面沿用 ClassIsland 原生组件库的紧凑列表风格：文件夹以可折叠分组展示，组件的归类与添加操作收在条目右侧的“更多”菜单和右键菜单里，避免打断列表。
- 文件夹设置保存在插件配置目录的 `ComponentLibrary.json`，配置损坏时备份为 `.corrupt` 并回退为全部按插件自动归类。

## 兼容性

- 面向 ClassIsland 2.1.0.0 开发，插件 API 版本 2.1.0.0。
- 隐藏/折叠通过反射修改 `SettingsPageInfo` 的 `HideDefault` 与 `GroupId` 实现，不注销页面。未来版本若侧边栏机制变化，会降级为不生效，而不会导致应用崩溃。
- 组件库增强通过 Harmony 在 `EditModeView.OpenComponentsLibDrawer` 与 `ComponentsSettingsPage` 的构造后替换这两个界面的组件库内容；找不到对应方法时会跳过增强并记录日志，不影响 ClassIsland 与插件其余功能。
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
