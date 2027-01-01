namespace ClassIslandPlus.Core.Components;

/// <summary>组件库中的一项可交互元素：要么是组件，要么是文件夹头。</summary>
public enum ComponentLibraryNodeKind
{
    Component = 0,
    Folder = 1
}

/// <summary>
/// 组件库树的一个节点，供树形界面绑定。
/// </summary>
/// <param name="Kind">节点类型。</param>
/// <param name="Key">节点唯一键。</param>
/// <param name="Title">显示标题。</param>
/// <param name="Subtitle">副标题（组件描述或文件夹计数）。</param>
/// <param name="ComponentId">组件 GUID；文件夹节点为 null。</param>
/// <param name="Depth">层级：0 为顶层文件夹，1 为文件夹内组件。</param>
public sealed record ComponentLibraryNode(
    ComponentLibraryNodeKind Kind,
    string Key,
    string Title,
    string Subtitle,
    string? ComponentId,
    int Depth);
