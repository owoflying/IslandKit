# 依赖测试实例插件

仅用于测试 **ClassIsland+ 功能 4（依赖选择窗口）** 的空插件，不实现任何功能。

## 内容

- `DependencyTestPlugin.csproj` / `Plugin.cs`：最小 ClassIsland 插件入口，`Initialize` 故意留空。
- `manifest.yml`：`id: classislandplus.dependencytest`，声明 **18 个混合依赖**。
- `classislandplus.dependencytest.cipx`：打包好的插件包（可直接拖入 ClassIsland 安装）。
- `inject_dependency_test_index.py`：把测试插件与虚拟依赖节点注入 ClassIsland 的市场索引。

## 依赖设计（覆盖功能 4 的各种情况）

| 情况 | 依赖 |
| --- | --- |
| 必选、未安装、市场中可解析（默认勾选） | `lrs2187.LibPinyin`、`SystemTools`、`grantUiAccess`、`gordon.randompicker`、`dev.hellowrc.classIslandHide`、`bywhite.mediaisland`、`AdvancedTimeIsland` |
| 可选、默认不勾选、不选无警告 | `CIImage`、`lrs2187.sai`、`com.fengjian868.holidaycountdown`、`test.dep.optionalChain` |
| 已安装（不默认勾选、不警告、不重复下载、不展开其依赖） | `FancyAnima`、`classisland.startUpAsAdmin`（必选）；`ink.lipoly.ext.lychee`、`TranTMenu`（可选） |
| 市场中找不到（不可解析，只提示不警告） | `fictive.deep.required`（必选）、`fictive.missing.optional`（可选） |
| 依赖的依赖（嵌套链） | `test.dep.nodeA` → `test.dep.nodeB`/`test.dep.nodeC` → `test.dep.shared` → `lrs2187.LibPinyin` |
| 循环依赖 | `test.dep.nodeA` ↔ `test.dep.nodeB` |
| 共享依赖被多条路径依赖（升级为必选、取最小深度） | `test.dep.shared`、`test.dep.nodeC` |
| 可选链里又带必选依赖 | `test.dep.optionalChain` → `CIImage`（必选） |

## 使用方法

1. 构建并打包插件（可选，`.cipx` 已随仓库提供）：
   ```powershell
   dotnet build tests\DependencyTestPlugin\DependencyTestPlugin.csproj
   ```
2. 注入测试条目（会同时生成 `TestIndexEntries.json`，保证功能 3 刷新索引后测试条目不丢失）：
   ```
   python tests\DependencyTestPlugin\inject_dependency_test_index.py <ClassIsland数据目录>\Config\PluginsIndex\Default\index.v2.json
   ```
3. 重启 ClassIsland（或在插件市场点「从缓存重载插件源」）。
4. 在【设置】→【插件】的市场里搜索「依赖测试实例插件」，点「安装」，即可看到依赖选择窗口。

> `TestIndexEntries.json` 放在插件配置目录 `Config/Plugins/classislandplus/`。
> 删除该文件并重新刷新网页市场即可恢复纯净索引。
