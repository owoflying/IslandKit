using System.Reflection;
using Avalonia.Controls;
using Avalonia.Threading;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Extensions.Registry;
using ClassIsland.Core.Models.SettingsWindow;
using ClassIsland.Core.Services.Registry;
using ClassIsland.Shared;
using ClassIslandPlus.Core.Sidebar;
using FluentAvalonia.UI.Controls;
using HarmonyLib;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ClassIslandPlus.Sidebar;

/// <summary>
/// 驱动 ClassIsland 设置窗口侧边栏的显示/折叠/隐藏逻辑。
/// 核心手段：在侧边栏重建前修改 <see cref="SettingsPageInfo"/> 的 HideDefault 与 GroupId，
/// 而不注销页面。隐藏的页面依然可通过 URI 临时打开。
/// </summary>
public sealed class SidebarService
{
    private const string SettingsWindowTypeName = "ClassIsland.Views.SettingsWindowNew";
    private const string BuildMenuMethodName = "BuildNavigationMenuItems";
    private const string SelectNavItemMethodName = "SelectNavigationItem";
    private const string LogPrefix = "[ClassIsland+] ";

    /// <summary>折叠页面在侧边栏中归入的分组 ID。</summary>
    public const string CollapseGroupId = "classislandplus.collapsed";

    /// <summary>折叠分组的显示名称。</summary>
    public const string CollapseGroupName = "折叠";

    /// <summary>折叠分组图标（Fluent 图标 chevron_double_down_regular，U+E440）。</summary>
    public const string CollapseGroupIcon = "\ue440";

    /// <summary>【ClassIsland+】分组的 ID。</summary>
    public const string PlusGroupId = SidebarPolicy.PlusGroupId;

    /// <summary>【ClassIsland+】分组的显示名称。</summary>
    public const string PlusGroupName = SidebarPolicy.PlusGroupName;

    /// <summary>本插件增强页面所属分组的图标（Fluent 图标，U+EA37）。</summary>
    public const string PlusGroupIcon = "\uea37";

    private static ILogger? _logger;

    private readonly SidebarSettingsStore _store;
    private readonly Dictionary<string, bool> _originalHideDefault = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string?> _originalGroupId = new(StringComparer.Ordinal);
    private readonly Dictionary<string, FieldInfo?> _backingFieldCache = new(StringComparer.Ordinal);
    private bool _patchInstalled;
    private MethodInfo? _buildMenuMethod;
    private MethodInfo? _selectNavItemMethod;
    private MethodInfo? _findSelectionIndicatorMethod;
    private int _refreshGeneration;

    public SidebarService(string configDirectory)
    {
        string filePath = Path.Combine(configDirectory, "Sidebar.json");
        _store = new SidebarSettingsStore(filePath, [SidebarPolicy.OwnPageId]);
        _store.Load();
        if (_store.LastError != null)
        {
            Log(_store.LastError);
        }

        try
        {
            _logger = IAppHost.Host?.Services.GetService<ILoggerFactory>()?.CreateLogger("ClassIslandPlus");
        }
        catch
        {
            // 日志服务不可用时仍然可以工作。
        }
    }

    public SidebarSettingsStore Store => _store;

    /// <summary>已安装 Harmony 补丁时返回 true。</summary>
    public bool IsPatched => _patchInstalled;

    /// <summary>尝试安装菜单重建补丁。重复调用安全。</summary>
    public void InstallPatch()
    {
        if (_patchInstalled)
        {
            return;
        }

        try
        {
            Type? windowType = AccessTools.TypeByName(SettingsWindowTypeName);
            MethodInfo? method = windowType == null
                ? null
                : AccessTools.Method(windowType, BuildMenuMethodName, Type.EmptyTypes);
            if (method == null || windowType == null)
            {
                Log("找不到设置窗口的侧边栏重建方法，已降级为仅打开设置页时应用。");
                return;
            }

            Harmony harmony = new("classislandplus.sidebar");
            harmony.Patch(
                method,
                prefix: new HarmonyMethod(typeof(SidebarService), nameof(BuildNavigationMenuItemsPrefix)),
                postfix: new HarmonyMethod(typeof(SidebarService), nameof(BuildNavigationMenuItemsPostfix)));
            _buildMenuMethod = method;
            _selectNavItemMethod = AccessTools.Method(
                windowType,
                SelectNavItemMethodName,
                [typeof(SettingsPageInfo)]);
            _findSelectionIndicatorMethod = AccessTools.Method(
                typeof(NavigationView),
                "FindSelectionIndicator",
                [typeof(object)]);
            _patchInstalled = true;
            Log("已挂钩设置窗口侧边栏重建流程。");
        }
        catch (Exception ex)
        {
            Log($"安装侧边栏补丁失败，已降级为仅部分生效：{ex.Message}");
        }
    }

    /// <summary>
    /// Harmony 前缀：在原方法重建侧边栏前把设置同步到注册信息。
    /// 必须永远不抛异常，否则会影响设置窗口打开。
    /// </summary>
    private static void BuildNavigationMenuItemsPrefix()
    {
        try
        {
            if (IAppHost.TryGetService<SidebarService>() is { } service)
            {
                service.ApplyToRegistry();
            }
        }
        catch (Exception ex)
        {
            Log($"应用侧边栏设置失败：{ex.Message}");
        }
    }

    /// <summary>
    /// Harmony 后缀：把“折叠”分组固定到底部，修复分组插在中间的问题。
    /// 必须永远不抛异常。
    /// </summary>
    private static void BuildNavigationMenuItemsPostfix(object __instance)
    {
        try
        {
            MoveCollapsedGroupToBottom(__instance);
        }
        catch (Exception ex)
        {
            Log($"调整折叠分组位置失败：{ex.Message}");
        }
    }

    private static void MoveCollapsedGroupToBottom(object window)
    {
        Type? windowType = AccessTools.TypeByName(SettingsWindowTypeName);
        if (windowType == null || window is not Window)
        {
            return;
        }

        if (AccessTools.Field(windowType, "NavigationView")?.GetValue(window) is not NavigationView navigationView)
        {
            return;
        }

        IList<object> items = navigationView.MenuItems;
        NavigationViewItem? collapseGroup = items.OfType<NavigationViewItem>().FirstOrDefault(item =>
            item.Tag is SettingsPageInfo info &&
            string.Equals(info.GroupId, CollapseGroupId, StringComparison.Ordinal));
        if (collapseGroup == null || (items.Count > 0 && ReferenceEquals(items[^1], collapseGroup)))
        {
            return;
        }

        items.Remove(collapseGroup);

        // 清理移动后悬在末尾的悬空分隔符。
        while (items.Count > 0 && items[^1] is NavigationViewItemSeparator)
        {
            items.RemoveAt(items.Count - 1);
        }

        // 在底部保留与上方分类之间的分隔。
        if (items.Count > 0 && items[^1] is not NavigationViewItemSeparator)
        {
            items.Add(new NavigationViewItemSeparator());
        }

        items.Add(collapseGroup);
    }

    /// <summary>获取当前注册的所有侧边栏候选页面快照（分组与默认隐藏状态始终是原始值）。</summary>
    public IReadOnlyList<SidebarPageSnapshot> GetPages()
    {
        List<SidebarPageSnapshot> pages = [];
        // 复制一份避免极端情况下注册表在枚举时被插件修改。
        SettingsPageInfo[] registered = SettingsWindowRegistryService.Registered.ToArray();
        foreach (SettingsPageInfo info in registered)
        {
            RecordOriginalState(info);
            pages.Add(new SidebarPageSnapshot(
                info.Id,
                info.Name,
                (int)info.Category,
                _originalGroupId[info.Id],
                _originalHideDefault[info.Id]));
        }

        return pages;
    }

    public bool IsPageShownByDefault(string pageId)
    {
        bool original = _originalHideDefault.TryGetValue(pageId, out bool value) && value;
        return !original;
    }

    public string? GetGroupName(string? groupId)
    {
        if (groupId == null)
        {
            return null;
        }

        return SettingsWindowRegistryService.Groups.TryGetValue(groupId, out SettingsPageGroupInfo? group)
            ? group.Name
            : null;
    }

    /// <summary>设置页面的显示状态，并立刻刷新已打开的设置窗口侧边栏。</summary>
    public bool SetState(string pageId, SidebarPageState state)
    {
        if (string.Equals(pageId, SidebarPolicy.OwnPageId, StringComparison.Ordinal) && state != SidebarPageState.Shown)
        {
            return false;
        }

        bool changed = _store.SetState(pageId, state);
        if (!changed)
        {
            // 即使存储没有变化，也刷新一次注册信息，修正被其它插件改动的情况。
            ApplyToRegistry();
            RefreshOpenWindow();
            return false;
        }

        ApplyToRegistry();
        RefreshOpenWindow();
        return true;
    }

    public bool SetHidden(string pageId, bool hidden)
    {
        return SetState(pageId, hidden ? SidebarPageState.Hidden : SidebarPageState.Shown);
    }

    public bool ResetAll()
    {
        bool changed = _store.Reset();
        ApplyToRegistry();
        RefreshOpenWindow();
        return changed;
    }

    /// <summary>把存储中的状态写回注册信息。返回是否有页面状态或分组发生变化。</summary>
    public bool ApplyToRegistry()
    {
        EnsureCollapseGroupRegistered();
        EnsurePlusGroupRegistered();
        bool anyChanged = false;
        SettingsPageInfo[] registered = SettingsWindowRegistryService.Registered.ToArray();
        foreach (SettingsPageInfo info in registered)
        {
            RecordOriginalState(info);
            bool isOwn = string.Equals(info.Id, SidebarPolicy.OwnPageId, StringComparison.Ordinal);
            bool originalHide = _originalHideDefault[info.Id];
            string? originalGroup = _originalGroupId[info.Id];
            SidebarPageState state = isOwn ? SidebarPageState.Shown : _store.GetState(info.Id);

            bool shouldHide = isOwn
                ? false
                : originalHide || state == SidebarPageState.Hidden;

            if (SetField(info, "HideDefault", "<HideDefault>k__BackingField", shouldHide))
            {
                anyChanged = true;
            }

            string? targetGroup = originalGroup;
            if (!isOwn && !originalHide && state == SidebarPageState.Collapsed)
            {
                targetGroup = CollapseGroupId;
            }

            if (SetField(info, "GroupId", "<GroupId>k__BackingField", targetGroup))
            {
                anyChanged = true;
            }
        }

        if (anyChanged)
        {
            // 兜底：如果第三方插件改写了本插件页面的隐藏状态，强制恢复可见。
            EnsureOwnPageVisible();
        }

        return anyChanged;
    }

    /// <summary>把页面临时打开（不改变其显示状态），并保留返回路径以便回到管理页。</summary>
    public bool OpenPageTemporarily(string pageId)
    {
        try
        {
            ClassIsland.Core.Abstractions.Services.IUriNavigationService? nav =
                IAppHost.TryGetService<ClassIsland.Core.Abstractions.Services.IUriNavigationService>();
            if (nav == null)
            {
                Log("无法获取 Uri 导航服务，无法临时打开页面。");
                return false;
            }

            // ci_keepHistory=true 让设置窗口保留返回栈，隐藏页面顶部会出现返回按钮。
            nav.NavigateWrapped(new Uri($"classisland://app/settings/{pageId}?ci_keepHistory=true"));
            return true;
        }
        catch (Exception ex)
        {
            Log($"临时打开页面 {pageId} 失败：{ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// 重建已打开设置窗口的侧边栏。
    /// 不在控件事件中同步重建，也不立刻选中尚未实体化的新菜单项，
    /// 避免 FluentAvalonia NavigationView 的选择指示器自投递循环导致界面卡死。
    /// </summary>
    public void RefreshOpenWindow()
    {
        int generation = Interlocked.Increment(ref _refreshGeneration);

        // 始终异步到下一轮调度，避免在 ComboBox 等控件的事件/绑定更新中重入界面。
        Dispatcher.UIThread.Post(() => RefreshCore(generation), DispatcherPriority.Background);
    }

    private void RefreshCore(int generation)
    {
        try
        {
            if (generation != Volatile.Read(ref _refreshGeneration))
            {
                return;
            }

            Type? windowType = AccessTools.TypeByName(SettingsWindowTypeName);
            object? window = FindOpenSettingsWindow(windowType);
            if (window == null)
            {
                // 设置窗口尚未创建，下次打开时会通过 Harmony 前缀应用设置。
                return;
            }

            if (AccessTools.Field(windowType!, "NavigationView")?.GetValue(window) is not NavigationView navigationView)
            {
                return;
            }

            MethodInfo? buildMethod = _buildMenuMethod ??
                                      AccessTools.Method(windowType!, BuildMenuMethodName, Type.EmptyTypes);
            if (buildMethod == null)
            {
                return;
            }

            object? viewModel = windowType?.GetProperty("ViewModel")?.GetValue(window);
            SettingsPageInfo? selectedPage =
                viewModel?.GetType().GetProperty("SelectedPageInfo")?.GetValue(viewModel) as SettingsPageInfo;

            // 重建菜单前记录各分组的展开状态，重建后恢复，避免每次切换都收起所有分组。
            Dictionary<string, bool> expansion = CaptureGroupExpansion(navigationView);

            // 重建只在菜单生成后进行：生成期间控件处于瞬时状态，不要中途清选中触发动画。
            buildMethod.Invoke(window, null);

            RestoreGroupExpansion(navigationView, expansion, selectedPage);

            // 新生成的 NavigationViewItem 还没有应用模板，此时直接设置 SelectedItem
            // 会让 FluentAvalonia 的选择指示器在找不到控件时不断以普通优先级重新投递自己，
            // 挤压并饿死更低优先级的布局任务，表现为界面“未响应”。因此等到指示器可用后再选中。
            RestoreSelectionWhenReady(windowType!, window, navigationView, selectedPage, generation, 0);
        }
        catch (Exception ex)
        {
            Log($"刷新设置窗口侧边栏失败：{ex.Message}");
        }
    }

    private static Dictionary<string, bool> CaptureGroupExpansion(NavigationView navigationView)
    {
        Dictionary<string, bool> expansion = new(StringComparer.Ordinal);
        foreach (NavigationViewItem item in navigationView.MenuItems.OfType<NavigationViewItem>())
        {
            if (item.Tag is SettingsPageInfo page && page.GroupId is { } groupId)
            {
                expansion[groupId] = item.IsExpanded;
            }
        }

        return expansion;
    }

    private static void RestoreGroupExpansion(
        NavigationView navigationView,
        Dictionary<string, bool> expansion,
        SettingsPageInfo? selectedPage)
    {
        foreach (NavigationViewItem item in navigationView.MenuItems.OfType<NavigationViewItem>())
        {
            if (item.Tag is not SettingsPageInfo page || page.GroupId is not { } groupId)
            {
                continue;
            }

            bool expanded = expansion.TryGetValue(groupId, out bool saved) && saved;
            if (selectedPage?.GroupId != null &&
                string.Equals(selectedPage.GroupId, groupId, StringComparison.Ordinal))
            {
                // 当前页所在的分组必须展开，否则其子项不会被实体化，也就无法安全地恢复选中。
                expanded = true;
            }

            item.IsExpanded = expanded;
        }
    }

    private void RestoreSelectionWhenReady(
        Type windowType,
        object window,
        NavigationView navigationView,
        SettingsPageInfo? selectedPage,
        int generation,
        int attempt)
    {
        try
        {
            if (generation != Volatile.Read(ref _refreshGeneration))
            {
                return;
            }

            if (selectedPage == null)
            {
                return;
            }

            NavigationViewItem? target = FindMenuItem(navigationView, selectedPage);
            if (target == null)
            {
                // 页面被隐藏（不在侧边栏中）时没有对应菜单项，保持未选中即可。
                return;
            }

            if (FindSelectionIndicator(navigationView, target) == null)
            {
                // 控件尚未实体化，稍后重试；绝不在这里直接设置 SelectedItem。
                if (attempt < 40)
                {
                    DispatcherTimer.RunOnce(
                        () => RestoreSelectionWhenReady(windowType, window, navigationView, selectedPage, generation, attempt + 1),
                        TimeSpan.FromMilliseconds(50));
                }

                return;
            }

            MethodInfo? selectMethod = _selectNavItemMethod ??
                                       AccessTools.Method(windowType, SelectNavItemMethodName, [typeof(SettingsPageInfo)]);
            if (selectMethod != null)
            {
                selectMethod.Invoke(window, [selectedPage]);
                return;
            }

            TrySetSelectedItem(navigationView, target);
        }
        catch (Exception ex)
        {
            Log($"恢复侧边栏选中项失败：{ex.Message}");
        }
    }

    private static NavigationViewItem? FindMenuItem(NavigationView navigationView, SettingsPageInfo page)
    {
        foreach (object top in navigationView.MenuItems)
        {
            if (top is not NavigationViewItem item)
            {
                continue;
            }

            if (ReferenceEquals(item.Tag, page))
            {
                return item;
            }

            foreach (object child in item.MenuItems)
            {
                if (child is NavigationViewItem childItem && ReferenceEquals(childItem.Tag, page))
                {
                    return childItem;
                }
            }
        }

        return null;
    }

    private Control? FindSelectionIndicator(NavigationView navigationView, NavigationViewItem item)
    {
        try
        {
            return _findSelectionIndicatorMethod?.Invoke(navigationView, [item]) as Control;
        }
        catch
        {
            return null;
        }
    }

    private static void TrySetSelectedItem(NavigationView navigationView, object? item)
    {
        try
        {
            if (!ReferenceEquals(navigationView.SelectedItem, item))
            {
                navigationView.SelectedItem = item;
            }
        }
        catch
        {
            // 选择状态恢复失败不影响菜单更新。
        }
    }

    /// <summary>
    /// 在已创建的应用窗口中查找设置窗口。避免通过 DI 的 GetService 意外实例化尚未打开的设置窗口。
    /// </summary>
    private static object? FindOpenSettingsWindow(Type? windowType)
    {
        if (windowType == null)
        {
            return null;
        }

        try
        {
            ClassIsland.Core.AppBase? app = ClassIsland.Core.AppBase.Current;
            IReadOnlyList<Avalonia.Controls.Window>? windows = app?.DesktopLifetime?.Windows;
            if (windows != null)
            {
                foreach (Avalonia.Controls.Window window in windows)
                {
                    if (window.GetType() == windowType)
                    {
                        return window;
                    }
                }

                // 应用生命周期可用时，窗口尚未创建就说明还没打开过设置窗口，不要通过 DI 提前实例化。
                return null;
            }
        }
        catch
        {
            // 窗口枚举失败时回退到 DI。
        }

        return IAppHost.Host?.Services.GetService(windowType);
    }

    private void EnsureCollapseGroupRegistered()
    {
        if (!SettingsWindowRegistryService.Groups.ContainsKey(CollapseGroupId))
        {
            SettingsWindowRegistryService.Groups[CollapseGroupId] = new SettingsPageGroupInfo
            {
                IconExpression = CollapseGroupIcon,
                Name = CollapseGroupName
            };
        }
    }

    private void EnsurePlusGroupRegistered()
    {
        if (!SettingsWindowRegistryService.Groups.ContainsKey(PlusGroupId))
        {
            SettingsWindowRegistryService.Groups[PlusGroupId] = new SettingsPageGroupInfo
            {
                IconExpression = PlusGroupIcon,
                Name = PlusGroupName
            };
        }
    }

    private void EnsureOwnPageVisible()
    {
        foreach (SettingsPageInfo own in SettingsWindowRegistryService.Registered
                     .Where(x => string.Equals(x.Id, SidebarPolicy.OwnPageId, StringComparison.Ordinal))
                     .ToArray())
        {
            SetField(own, "HideDefault", "<HideDefault>k__BackingField", false);
            string? originalGroup = _originalGroupId.TryGetValue(own.Id, out string? group) ? group : null;
            SetField(own, "GroupId", "<GroupId>k__BackingField", originalGroup);
        }
    }

    private void RecordOriginalState(SettingsPageInfo info)
    {
        if (_originalHideDefault.ContainsKey(info.Id))
        {
            return;
        }

        _originalHideDefault[info.Id] = info.HideDefault;
        // 极端情况：在首次记录之前 GroupId 已经被写成折叠分组，则视为原始未分组。
        _originalGroupId[info.Id] = string.Equals(info.GroupId, CollapseGroupId, StringComparison.Ordinal)
            ? null
            : info.GroupId;
    }

    private bool SetField(SettingsPageInfo info, string propertyName, string fieldName, object? value)
    {
        PropertyInfo? property = info.GetType().GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public);
        if (property != null && Equals(property.GetValue(info), value))
        {
            return false;
        }

        FieldInfo? field;
        if (!_backingFieldCache.TryGetValue(fieldName, out field) || field == null)
        {
            field = info.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            _backingFieldCache[fieldName] = field;
        }

        if (field == null)
        {
            return false;
        }

        field.SetValue(info, value);
        return true;
    }

    private static void Log(string message)
    {
        Console.WriteLine(LogPrefix + message);
        try
        {
            _logger?.LogInformation("{Message}", LogPrefix + message);
        }
        catch
        {
            // 日志输出失败不能影响主流程。
        }
    }
}
