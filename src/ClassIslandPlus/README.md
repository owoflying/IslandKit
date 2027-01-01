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

## 兼容性

- 面向 ClassIsland 2.1.0.0 开发，插件 API 版本 2.1.0.0。
- 隐藏/折叠通过反射修改 `SettingsPageInfo` 的 `HideDefault` 与 `GroupId` 实现，不注销页面。未来版本若侧边栏机制变化，会降级为不生效，而不会导致应用崩溃。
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
