using System.Reflection;
using System.Runtime.CompilerServices;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Models.SettingsWindow;
using ClassIsland.Core.Services.Registry;
using ClassIsland.Shared;
using ClassIslandPlus.Core.Sidebar;
using HarmonyLib;

namespace ClassIslandPlus.Sidebar;

/// <summary>
/// 驱动 ClassIsland 设置窗口侧边栏的隐藏逻辑。
/// 核心手段：在侧边栏重建前修改 <see cref="SettingsPageInfo"/> 的 HideDefault 状态，
/// 而不是注销页面。这样隐藏的页面依然可通过 URI / 内部导航恢复访问。
/// </summary>
public sealed class SidebarService
{
    private const string SettingsWindowTypeName = "ClassIsland.Views.SettingsWindowNew";
    private const string BuildMenuMethodName = "BuildNavigationMenuItems";
    private static readonly string LogPrefix = "[ClassIsland+] ";

    private readonly SidebarSettingsStore _store;
    private readonly Dictionary<string, bool> _originalHideDefault = new(StringComparer.Ordinal);
    private readonly Dictionary<string, FieldInfo?> _backingFieldCache = new(StringComparer.Ordinal);
    private bool _patchInstalled;
    private MethodInfo? _buildMenuMethod;

    public SidebarService(string configDirectory)
    {
        string filePath = Path.Combine(configDirectory, "Sidebar.json");
        _store = new SidebarSettingsStore(filePath, [SidebarPolicy.OwnPageId]);
        _store.Load();
        if (_store.LastError != null)
        {
            Log(_store.LastError);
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
            if (method == null)
            {
                Log("找不到设置窗口的侧边栏重建方法，已降级为仅打开设置页时应用。");
                return;
            }

            Harmony harmony = new("classislandplus.sidebar");
            harmony.Patch(
                method,
                prefix: new HarmonyMethod(typeof(SidebarService), nameof(BuildNavigationMenuItemsPrefix)));
            _buildMenuMethod = method;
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

    /// <summary>获取当前注册的所有侧边栏候选页面快照。</summary>
    public IReadOnlyList<SidebarPageSnapshot> GetPages()
    {
        List<SidebarPageSnapshot> pages = [];
        foreach (SettingsPageInfo info in SettingsWindowRegistryService.Registered)
        {
            RecordOriginalState(info);
            pages.Add(new SidebarPageSnapshot(
                info.Id,
                info.Name,
                (int)info.Category,
                info.GroupId,
                GetOriginalHideDefault(info.Id)));
        }

        return pages;
    }

    public bool IsPageShownByDefault(string pageId)
    {
        bool original = _originalHideDefault.TryGetValue(pageId, out bool value)
            ? value
            : false;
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

    public bool SetHidden(string pageId, bool hidden)
    {
        if (string.Equals(pageId, SidebarPolicy.OwnPageId, StringComparison.Ordinal))
        {
            return false;
        }

        bool changed = _store.SetHidden(pageId, hidden);
        if (!changed)
        {
            return false;
        }

        ApplyToRegistry();
        RefreshOpenWindow();
        return true;
    }

    public bool ResetAll()
    {
        bool changed = _store.Reset();
        if (!changed)
        {
            return false;
        }

        ApplyToRegistry();
        RefreshOpenWindow();
        return true;
    }

    /// <summary>把存储中的隐藏设置写回注册信息。返回是否有页面状态变化。</summary>
    public bool ApplyToRegistry()
    {
        bool anyChanged = false;
        foreach (SettingsPageInfo info in SettingsWindowRegistryService.Registered)
        {
            RecordOriginalState(info);
            bool original = GetOriginalHideDefault(info.Id);
            bool shouldHide = !string.Equals(info.Id, SidebarPolicy.OwnPageId, StringComparison.Ordinal) &&
                              (original || _store.IsHidden(info.Id));

            if (!_originalHideDefault.TryGetValue(info.Id, out bool originalValue))
            {
                originalValue = original;
                _originalHideDefault[info.Id] = originalValue;
            }

            if (SetHideDefault(info, shouldHide))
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

    private void EnsureOwnPageVisible()
    {
        SettingsPageInfo? own = SettingsWindowRegistryService.Registered
            .FirstOrDefault(x => string.Equals(x.Id, SidebarPolicy.OwnPageId, StringComparison.Ordinal));
        if (own != null)
        {
            SetHideDefault(own, false);
        }
    }

    /// <summary>让已经打开的设置窗口重建侧边栏。</summary>
    public void RefreshOpenWindow()
    {
        try
        {
            Type? windowType = AccessTools.TypeByName(SettingsWindowTypeName);
            object? window = windowType == null
                ? null
                : IAppHost.Host?.Services.GetService(windowType);
            if (window == null || _buildMenuMethod == null)
            {
                return;
            }

            // CoreNavigate 的 UI 更新需要在 UI 线程执行。调用方通常已在 UI 线程，
            // 这里直接调用以避免菜单重建时序不确定。
            _buildMenuMethod.Invoke(window, null);
        }
        catch (Exception ex)
        {
            Log($"刷新设置窗口侧边栏失败：{ex.Message}");
        }
    }

    private void RecordOriginalState(SettingsPageInfo info)
    {
        if (!_originalHideDefault.ContainsKey(info.Id))
        {
            _originalHideDefault[info.Id] = info.HideDefault;
        }
    }

    private bool GetOriginalHideDefault(string pageId)
    {
        return _originalHideDefault.TryGetValue(pageId, out bool value) && value;
    }

    private bool SetHideDefault(SettingsPageInfo info, bool value)
    {
        if (info.HideDefault == value)
        {
            return false;
        }

        FieldInfo? field = null;
        if (!_backingFieldCache.TryGetValue(info.Id, out field) || field == null)
        {
            field = info.GetType().GetField(
                "<HideDefault>k__BackingField",
                BindingFlags.Instance | BindingFlags.NonPublic);
            _backingFieldCache[info.Id] = field;
        }

        if (field == null)
        {
            return false;
        }

        field.SetValue(info, value);
        return info.HideDefault == value;
    }

    private static void Log(string message)
    {
        Console.WriteLine(LogPrefix + message);
    }
}
