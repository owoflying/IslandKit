# -*- coding: utf-8 -*-
"""把用户可见的项目名从 ClassIsland+ 改为 IslandKit。

内部标识（命名空间、程序集名、插件 ID、Harmony ID、页面 ID、配置/缓存目录名、
项目文件与目录路径）一律保持不变，确保已有配置与兼容性不受影响。
"""
import io
import os

ROOT = r"D:\dsh\flying-cl+"

# (相对路径, 旧文本, 新文本) —— 均为用户可见文本
REPLACEMENTS = [
    # 插件清单：显示名 / 作者 / 项目 URL
    (r"src\ClassIslandPlus\manifest.yml", "name: ClassIsland+", "name: IslandKit"),
    (r"src\ClassIslandPlus\manifest.yml", "url: https://example.invalid/ClassIslandPlus",
     "url: https://github.com/owoflying/IslandKit"),
    (r"src\ClassIslandPlus\manifest.yml", "author: ClassIsland+ contributors", "author: IslandKit contributors"),

    # 侧边栏分组显示名（ID 不变）
    (r"src\ClassIslandPlus.Core\Sidebar\SidebarPolicy.cs", 'public const string PlusGroupName = "ClassIsland+";',
     'public const string PlusGroupName = "IslandKit";'),
    (r"src\ClassIslandPlus.Core\Sidebar\SidebarPolicy.cs", "归入【ClassIsland+】分组", "归入【IslandKit】分组"),

    # 侧边栏管理页文案
    (r"src\ClassIslandPlus\Sidebar\SidebarItemViewModel.cs", "这是 ClassIsland+ 的管理入口", "这是 IslandKit 的管理入口"),

    # 侧边栏服务注释
    (r"src\ClassIslandPlus\Sidebar\SidebarService.cs", "【ClassIsland+】分组", "【IslandKit】分组"),

    # 插件市场设置页 InfoBar
    (r"src\ClassIslandPlus\Marketplace\MarketplaceSettingsPage.axaml",
     "ClassIsland+ 及其作者、以及该网页市场项目", "IslandKit 及其作者、以及该网页市场项目"),

    # 免责声明 / 警告文案
    (r"src\ClassIslandPlus\Dependencies\DependencyInstallService.cs",
     "免责声明：ClassIsland+ 不对因缺少依赖导致的插件异常或数据损失负责。",
     "免责声明：IslandKit 不对因缺少依赖导致的插件异常或数据损失负责。"),
    (r"src\ClassIslandPlus\Marketplace\MarketplaceService.cs",
     "免责声明：ClassIsland+ 不对因缺少依赖导致的插件异常或数据损失负责。",
     "免责声明：IslandKit 不对因缺少依赖导致的插件异常或数据损失负责。"),
    (r"src\ClassIslandPlus\Marketplace\MarketplaceService.cs",
     '"ClassIsland+ 与其作者不对插件内容、可用性、安全性或由此造成的任何损失负责。"',
     '"IslandKit 与其作者不对插件内容、可用性、安全性或由此造成的任何损失负责。"'),

    # 根 README / LICENSE / 图标生成脚本
    (r"README.md", "# ClassIsland+", "# IslandKit"),
    (r"README.md", "Copyright (c) 2027 ClassIsland+ contributors", "Copyright (c) 2027 IslandKit contributors"),
    (r"LICENSE", "Copyright (c) 2027 ClassIsland+ contributors", "Copyright (c) 2027 IslandKit contributors"),
    (r"tools\generate_icon.py", "生成 ClassIsland+ 插件图标", "生成 IslandKit 插件图标"),

    # 测试插件说明（其内部 id/命名空间保持不变）
    (r"tests\DependencyTestPlugin\README.md", "ClassIsland+ 功能 4", "IslandKit 功能 4"),
    (r"tests\DependencyTestPlugin\Plugin.cs", "测试 ClassIsland+ 功能 4", "测试 IslandKit 功能 4"),
    (r"tests\DependencyTestPlugin\manifest.yml", "测试 ClassIsland+ 功能4", "测试 IslandKit 功能4"),
    (r"tests\DependencyTestPlugin\manifest.yml", "author: ClassIsland+ test", "author: IslandKit test"),
    (r"tests\DependencyTestPlugin\inject_dependency_test_index.py", "测试 ClassIsland+ 功能 4", "测试 IslandKit 功能 4"),
    (r"tests\DependencyTestPlugin\inject_dependency_test_index.py", '"Author": "ClassIsland+ test",',
     '"Author": "IslandKit test",'),

    # 单测中的显示名断言与模拟数据
    (r"tests\ClassIslandPlus.Core.Tests\SidebarSettingsStoreTests.cs",
     'Assert.Equal("ClassIsland+", SidebarPolicy.PlusGroupName);',
     'Assert.Equal("IslandKit", SidebarPolicy.PlusGroupName);'),
    (r"tests\ClassIslandPlus.Core.Tests\ComponentSourceResolverTests.cs",
     'new("classislandplus", "ClassIsland+",', 'new("classislandplus", "IslandKit",'),
    (r"tests\ClassIslandPlus.Core.Tests\ComponentSourceResolverTests.cs",
     'Assert.Equal("ClassIsland+", name);', 'Assert.Equal("IslandKit", name);'),
]

LOG_PREFIX_FILES = [
    r"src\ClassIslandPlus\ComponentLibrary\ComponentLibraryService.cs",
    r"src\ClassIslandPlus\ComponentLibrary\ComponentLibraryHooks.cs",
    r"src\ClassIslandPlus\Sidebar\SidebarService.cs",
    r"src\ClassIslandPlus\Marketplace\MarketplaceService.cs",
    r"src\ClassIslandPlus\Marketplace\MarketplaceDownloadService.cs",
    r"src\ClassIslandPlus\Dependencies\DependencyInstallService.cs",
    r"src\ClassIslandPlus\Dependencies\DependencyInstallHooks.cs",
    r"src\ClassIslandPlus\Dependencies\DependencySelectionWindow.cs",
    r"src\ClassIslandPlus\Plugin.cs",
]


def read(path):
    with io.open(path, "r", encoding="utf-8", newline="") as f:
        return f.read()


def write(path, text):
    with io.open(path, "w", encoding="utf-8", newline="") as f:
        f.write(text)


def main():
    changed = 0
    for rel, old, new in REPLACEMENTS:
        path = os.path.join(ROOT, rel)
        text = read(path)
        if old not in text:
            print("MISS:", rel, "|", old[:70])
            continue
        write(path, text.replace(old, new))
        changed += 1

    # 日志前缀：仅替换字符串字面量，不动命名空间/ID
    for rel in LOG_PREFIX_FILES:
        path = os.path.join(ROOT, rel)
        text = read(path)
        if "[ClassIsland+] " in text:
            write(path, text.replace("[ClassIsland+] ", "[IslandKit] "))
            changed += 1
        else:
            print("MISS prefix:", rel)

    print("changed files:", changed)


if __name__ == "__main__":
    main()
