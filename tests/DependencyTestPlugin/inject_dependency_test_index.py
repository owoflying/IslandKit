#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""把「依赖测试实例插件」及其虚拟依赖节点注入 ClassIsland 的市场索引。

用途：测试 ClassIsland+ 功能 4（依赖选择窗口）。
只修改 Config/PluginsIndex/Default/index.v2.json，不改动任何插件代码或 ClassIsland 本体。
用法：python inject_dependency_test_index.py <index.v2.json 路径>

注意：如果启用了「插件市场增强」，网页市场刷新会重新生成索引并覆盖测试条目。
      注入后请避免点击设置页里的「刷新网页插件市场」，或先关闭该功能再注入；
      重启 ClassIsland 后 ClassIsland 会从缓存加载索引，测试条目即可显示。
"""
import io
import json
import os
import sys

# 虚拟节点：用于构造嵌套依赖、循环依赖、共享依赖等极端情况。
# 字段与 ClassIsland 的 index.v2.json 中插件条目一致。
VIRTUAL_NODES = [
    # nodeA: 必选；再依赖 nodeB（嵌套）、nodeC（可选）；nodeB 又回指 nodeA（循环）
    ("test.dep.nodeA", "测试节点 A（嵌套+循环）", [
        {"Id": "test.dep.nodeB", "IsRequired": True},
        {"Id": "test.dep.nodeC", "IsRequired": False},
    ]),
    ("test.dep.nodeB", "测试节点 B（循环回指）", [
        {"Id": "test.dep.nodeA", "IsRequired": True},
        {"Id": "test.dep.shared", "IsRequired": True},
    ]),
    ("test.dep.nodeC", "测试节点 C（可选链）", [
        {"Id": "test.dep.shared", "IsRequired": False},
    ]),
    ("test.dep.shared", "测试共享节点（被多条路径依赖）", [
        {"Id": "lrs2187.LibPinyin", "IsRequired": True},
    ]),
    ("test.dep.optionalChain", "测试可选链入口", [
        {"Id": "test.dep.nodeC", "IsRequired": False},
        {"Id": "CIImage", "IsRequired": True},
    ]),
]

# 测试插件自身的依赖（与 manifest.yml 保持一致）。
MAIN_DEPENDENCIES = [
    ("test.dep.nodeA", True),
    ("lrs2187.LibPinyin", True),
    ("SystemTools", True),
    ("grantUiAccess", True),
    ("gordon.randompicker", True),
    ("dev.hellowrc.classIslandHide", True),
    ("bywhite.mediaisland", True),
    ("fictive.deep.required", True),
    ("AdvancedTimeIsland", True),
    ("FancyAnima", True),                  # 已安装
    ("classisland.startUpAsAdmin", True),  # 已安装
    ("test.dep.optionalChain", False),
    ("CIImage", False),
    ("lrs2187.sai", False),
    ("com.fengjian868.holidaycountdown", False),
    ("fictive.missing.optional", False),
    ("ink.lipoly.ext.lychee", False),      # 已安装
    ("TranTMenu", False),                  # 已安装
]

MAIN_ID = "classislandplus.dependencytest"


def make_entry(plugin_id, name, deps):
    # deps 统一为 [{"Id": str, "IsRequired": bool}, ...]
    dep_list = [{"Id": d["Id"], "IsRequired": bool(d["IsRequired"])} for d in deps]
    return {
        "DownloadUrl": "",
        "DownloadMd5": "",
        "Manifest": {
            "EntranceAssembly": "",
            "Name": name,
            "Id": plugin_id,
            "Description": "功能 4 依赖测试用节点，不对应真实插件。",
            "Icon": "icon.png",
            "Readme": "https://example.invalid/README.md",
            "Url": "https://example.invalid",
            "Version": "1.0.0.0",
            "ApiVersion": "2.1.0.0",
            "Author": "ClassIsland+ test",
            "Dependencies": dep_list,
        },
        "RealIconPath": "",
        "DownloadCount": 0,
        "StarsCount": 0,
    }


def main():
    if len(sys.argv) < 2:
        print("用法: python inject_dependency_test_index.py <index.v2.json 路径>")
        return 1
    path = sys.argv[1]
    with io.open(path, "r", encoding="utf-8") as f:
        data = json.load(f)
    plugins = data.setdefault("Plugins", [])

    # 幂等：先移除旧的测试条目
    test_ids = {MAIN_ID} | {n[0] for n in VIRTUAL_NODES}
    data["Plugins"] = [p for p in plugins if p.get("Manifest", {}).get("Id") not in test_ids]

    test_entries = []
    for pid, name, deps in VIRTUAL_NODES:
        entry = make_entry(pid, name, deps)
        test_entries.append(entry)
        data["Plugins"].append(entry)
    main_deps = [{"Id": d, "IsRequired": r} for d, r in MAIN_DEPENDENCIES]
    main_entry = make_entry(MAIN_ID, "依赖测试实例插件", main_deps)
    test_entries.append(main_entry)
    data["Plugins"].append(main_entry)

    tmp = path + ".tmp"
    with io.open(tmp, "w", encoding="utf-8", newline="\n") as f:
        json.dump(data, f, ensure_ascii=False, indent=2)
    os.replace(tmp, path)

    # 同时写出「本地测试条目」文件：功能 3 刷新索引时会自动把这些条目合并回去，
    # 避免测试条目被网页市场数据覆盖。
    entries_path = os.path.join(os.path.dirname(path), "..", "..", "Plugins",
                                "classislandplus", "TestIndexEntries.json")
    entries_path = os.path.abspath(entries_path)
    with io.open(entries_path + ".tmp", "w", encoding="utf-8", newline="\n") as f:
        json.dump(test_entries, f, ensure_ascii=False, indent=2)
    os.replace(entries_path + ".tmp", entries_path)
    print("已写出本地测试条目文件：%s" % entries_path)
    print("已注入 %d 个测试条目；索引共 %d 个插件。" % (len(test_ids), len(data["Plugins"])))
    return 0


if __name__ == "__main__":
    sys.exit(main())
