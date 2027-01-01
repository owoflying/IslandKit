using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Models.Components;
using ClassIsland.Shared;
using HarmonyLib;

namespace ClassIslandPlus.ComponentLibrary;

/// <summary>
/// 把增强后的组件库接入 ClassIsland 的两个界面：
/// 主界面编辑模式的“组件库”抽屉，以及【设置】→【组件】→【组件库】页签。
/// 使用 Harmony 在不修改 ClassIsland 本体的前提下替换这两个界面的组件库内容。
/// </summary>
public static class ComponentLibraryHooks
{
    private const string LogPrefix = "[ClassIsland+] ";
    private const string EditModeViewTypeName = "ClassIsland.Controls.EditMode.EditModeView";
    private const string ComponentsSettingsPageTypeName = "ClassIsland.Views.SettingPages.ComponentsSettingsPage";

    private static readonly ConditionalWeakTable<object, ComponentLibraryView> EditModeViews = new();
    private static bool _installed;
    private static ComponentLibraryService? _service;

    /// <summary>安装补丁。重复调用安全。</summary>
    public static void Install(ComponentLibraryService service)
    {
        _service = service;
        if (_installed)
        {
            return;
        }

        try
        {
            Type? editModeViewType = AccessTools.TypeByName(EditModeViewTypeName);
            MethodInfo? openDrawer = editModeViewType == null
                ? null
                : AccessTools.Method(editModeViewType, "OpenComponentsLibDrawer");
            if (openDrawer != null)
            {
                new Harmony("classislandplus.components.editmode").Patch(
                    openDrawer,
                    postfix: new HarmonyMethod(typeof(ComponentLibraryHooks), nameof(OpenComponentsLibDrawerPostfix)));
            }
            else
            {
                Log("找不到编辑模式的组件库抽屉方法，已跳过该界面的增强。");
            }

            Type? pageType = AccessTools.TypeByName(ComponentsSettingsPageTypeName);
            ConstructorInfo? pageCtor = pageType == null ? null : AccessTools.Constructor(pageType);
            if (pageCtor != null)
            {
                new Harmony("classislandplus.components.settingspage").Patch(
                    pageCtor,
                    postfix: new HarmonyMethod(typeof(ComponentLibraryHooks), nameof(ComponentsPageConstructorPostfix)));
            }
            else
            {
                Log("找不到【组件】设置页，已跳过该界面的增强。");
            }

            _installed = true;
        }
        catch (Exception ex)
        {
            Log($"安装组件库界面补丁失败：{ex.Message}");
        }
    }

    /// <summary>编辑模式“组件库”抽屉打开后，替换抽屉内容为增强组件库。</summary>
    private static void OpenComponentsLibDrawerPostfix(object __instance)
    {
        try
        {
            ComponentLibraryService? service = _service ?? IAppHost.TryGetService<ComponentLibraryService>();
            if (service == null || __instance is not Control)
            {
                return;
            }

            ComponentLibraryView view = EditModeViews.GetValue(__instance, _ => new ComponentLibraryView());
            view.Attach(service);

            object? viewModel = __instance.GetType().GetProperty("ViewModel")?.GetValue(__instance);
            if (viewModel == null)
            {
                return;
            }

            // 打开抽屉时如果指定了目标列表，“添加”按钮会直接向该列表添加组件；
            // 没有目标列表时（例如从某个位置右键打开）只保留拖拽。
            IList<ComponentSettings>? targetList =
                viewModel.GetType().GetProperty("TargetComponentsList")?.GetValue(viewModel) as IList<ComponentSettings>;
            view.SetAddAction(targetList == null
                ? null
                : info => targetList.Add(CreateComponentSettings(info)));

            viewModel.GetType().GetProperty("MainDrawerContent")?.SetValue(viewModel, view);
        }
        catch (Exception ex)
        {
            Log($"增强编辑模式组件库失败：{ex.Message}");
        }
    }

    /// <summary>【组件】设置页构造完成后，把“组件库”页签换成增强组件库。</summary>
    private static void ComponentsPageConstructorPostfix(object __instance)
    {
        try
        {
            if (__instance is not Control page)
            {
                return;
            }

            ComponentLibraryService? service = _service ?? IAppHost.TryGetService<ComponentLibraryService>();
            if (service == null)
            {
                return;
            }

            TabControl? tabControl = FindTabControl(page);
            TabItem? libraryTab = tabControl?.Items
                .OfType<TabItem>()
                .FirstOrDefault(t => string.Equals(t.Header as string, "组件库"));
            if (libraryTab == null)
            {
                Log("在【组件】设置页中找不到“组件库”页签。");
                return;
            }

            ComponentLibraryView view = new();
            view.Attach(service);
            view.SetAddAction(info =>
            {
                object? command = page.GetType()
                    .GetProperty("AddSelectedComponentToMainLinesCommand")?
                    .GetValue(page);
                (command as System.Windows.Input.ICommand)?.Execute(info);
            });

            libraryTab.Content = view;
        }
        catch (Exception ex)
        {
            Log($"增强【组件】设置页的组件库失败：{ex.Message}");
        }
    }

    private static TabControl? FindTabControl(Control page)
    {
        // 优先沿可视树查找（构造时 Content 已挂上）；其次沿逻辑树兜底。
        foreach (Control control in page.GetVisualDescendants().OfType<Control>()
                     .Concat(page.GetLogicalDescendants().OfType<Control>()))
        {
            if (control is TabControl tabControl &&
                tabControl.Items.OfType<TabItem>().Any(t => string.Equals(t.Header as string, "组件库")))
            {
                return tabControl;
            }
        }

        return null;
    }

    /// <summary>
    /// 用与 ClassIsland 相同的规则初始化组件设置对象，保证添加到界面的组件能正常渲染与编辑。
    /// </summary>
    private static ComponentSettings CreateComponentSettings(ComponentInfo info)
    {
        ComponentSettings settings = new()
        {
            Id = info.Guid.ToString()
        };

        try
        {
            Type? baseType = info.ComponentType?.BaseType;
            Type? settingsType = baseType?.GetGenericArguments().FirstOrDefault();
            if (settingsType != null && settings.Settings == null)
            {
                settings.Settings = Activator.CreateInstance(settingsType);
            }
        }
        catch (Exception ex)
        {
            Log($"初始化组件设置失败（{info.Name}）：{ex.Message}");
        }

        return settings;
    }

    private static void Log(string message)
    {
        Console.WriteLine(LogPrefix + message);
    }
}
