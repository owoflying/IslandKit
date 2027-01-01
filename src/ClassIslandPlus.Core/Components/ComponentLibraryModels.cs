namespace ClassIslandPlus.Core.Components;

/// <summary>组件库中的组件条目，与 UI 框架无关，便于单元测试。</summary>
/// <param name="Id">组件 GUID 字符串。</param>
/// <param name="Name">组件显示名称。</param>
/// <param name="Description">组件描述。</param>
/// <param name="SourceId">来源插件 ID；内置组件为 <see cref="ComponentLibraryOrganizer.BuiltInSourceId"/>。</param>
/// <param name="SourceName">来源插件显示名称；内置组件为“ClassIsland 内置”。</param>
public sealed record ComponentEntry(
    string Id,
    string Name,
    string Description,
    string SourceId,
    string SourceName);

/// <summary>组件库中的一个文件夹分组。</summary>
/// <param name="Key">分组唯一键。自定义文件夹使用文件夹 ID，自动分组使用 "auto:来源ID"。</param>
/// <param name="Name">文件夹显示名称。</param>
/// <param name="IsCustom">是否为用户创建的文件夹。</param>
/// <param name="Items">该文件夹内的组件（已应用搜索与来源筛选）。</param>
public sealed record ComponentGroup(
    string Key,
    string Name,
    bool IsCustom,
    IReadOnlyList<ComponentEntry> Items);
