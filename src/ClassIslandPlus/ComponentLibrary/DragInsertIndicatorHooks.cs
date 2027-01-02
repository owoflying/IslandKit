using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Models.Components;
using ClassIsland.Shared;
using HarmonyLib;

namespace ClassIslandPlus.ComponentLibrary;

/// <summary>
/// 补回旧版 ClassIsland 的「组件添加指示器」：拖动组件库组件到主界面组件栏时，
/// 在会插入的两个组件之间亮起一根蓝色竖杆，表示松手后组件会插入到该位置。
///
/// 通过 Harmony 给两套 <c>...DropHandler.Validate</c>（DragOver 时调用）加后置补丁，
/// 按与原生 <c>GetTargetIndex</c> 相同的规则找出目标组件；竖杆用目标 ListBoxItem 的
/// 单边 BorderBrush/BorderThickness 画在组件边缘，与组件处于同一平面、受滚动区域裁剪，
/// 不会透出或跑到另一边。
///
/// 清理依赖：Drop/Execute/Leave 后置补丁、托管拖放 DragEnded 事件、以及 DragOver 超时兜底，
/// 确保松手即隐藏。找不到关键 API 时降级为不生效。
/// </summary>
public static class DragInsertIndicatorHooks
{
    private const string LogPrefix = "[IslandKit] ";
    private const string EditModeHandlerTypeName = "ClassIsland.Controls.EditMode.EditableComponentsListBoxDropHandler";
    private const string SettingsHandlerTypeName = "ClassIsland.Views.SettingPages.ComponentsSettingsPageDropHandler";

    private const int AutoHideMs = 160;

    private static bool _installed;
    private static ListBoxItem? _marked;
    private static bool _markedBefore;
    private static long _lastShown;
    private static DispatcherTimer? _timer;
    private static readonly IBrush Blue = new SolidColorBrush(Color.Parse("#0078D4"));

    public static void Install()
    {
        if (_installed)
        {
            return;
        }

        try
        {
            int patched = PatchHandler(EditModeHandlerTypeName, "dragindicator.editmode")
                          + PatchHandler(SettingsHandlerTypeName, "dragindicator.settings");
            if (patched == 0)
            {
                Log("找不到组件栏的拖放验证方法，已跳过添加指示器。");
                return;
            }

            SubscribeDragEnded();
            EnsureTimer();
            _installed = true;
            Log($"已补回组件添加指示器（{patched} 处拖放处理器）。");
        }
        catch (Exception ex)
        {
            Log($"安装组件添加指示器失败：{ex.Message}");
        }
    }

    private static void EnsureTimer()
    {
        if (_timer != null)
        {
            return;
        }

        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(60), DispatcherPriority.Background, (_, _) =>
        {
            if (_marked != null && Environment.TickCount64 - _lastShown > AutoHideMs)
            {
                Hide();
            }
        });
        _timer.Start();
    }

    private static int PatchHandler(string typeName, string harmonyId)
    {
        try
        {
            Type? handlerType = AccessTools.TypeByName(typeName);
            MethodInfo? validate = handlerType == null ? null : AccessTools.Method(handlerType, "Validate");
            if (validate == null)
            {
                return 0;
            }

            new Harmony("classislandplus.components." + harmonyId).Patch(
                validate,
                postfix: new HarmonyMethod(typeof(DragInsertIndicatorHooks), nameof(ValidatePostfix)));

            foreach (string name in new[] { "Execute", "Drop", "Leave" })
            {
                MethodInfo? m = AccessTools.Method(handlerType, name);
                if (m != null)
                {
                    new Harmony("classislandplus.components." + harmonyId + "." + name.ToLowerInvariant()).Patch(
                        m,
                        postfix: new HarmonyMethod(typeof(DragInsertIndicatorHooks), nameof(ExecutePostfix)));
                }
            }

            return 1;
        }
        catch (Exception ex)
        {
            Log($"接入 {typeName} 失败：{ex.Message}");
            return 0;
        }
    }

    private static void SubscribeDragEnded()
    {
        try
        {
            Type? serviceType = AccessTools.TypeByName(
                "Avalonia.Xaml.Interactions.DragAndDrop.ManagedDragDropService");
            object? instance = serviceType?.GetProperty("Instance",
                BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
            EventInfo? ended = serviceType?.GetEvent("DragEnded");
            Type? delegateType = ended?.EventHandlerType;
            if (instance == null || ended == null || delegateType == null)
            {
                return;
            }

            Action onEnded = () => Hide();
            Delegate? handler = delegateType == typeof(Action)
                ? onEnded
                : Delegate.CreateDelegate(delegateType, onEnded.Target, onEnded.Method, throwOnBindFailure: false)
                  ?? Delegate.CreateDelegate(delegateType,
                      typeof(DragInsertIndicatorHooks).GetMethod(nameof(OnDragEnded),
                          BindingFlags.NonPublic | BindingFlags.Static)!,
                      throwOnBindFailure: false);
            if (handler != null)
            {
                ended.AddEventHandler(instance, handler);
            }
        }
        catch (Exception ex)
        {
            Log($"订阅拖动结束事件失败：{ex.Message}");
        }
    }

    private static void ExecutePostfix() => Hide();

    private static void OnDragEnded(object? sender, EventArgs e) => Hide();

    /// <summary>DragOver 时调用：按原生 GetTargetIndex 的规则找出插入边界。</summary>
    private static void ValidatePostfix(object? sender, DragEventArgs e, object? sourceContext,
        object? targetContext, object? state)
    {
        try
        {
            ComponentLibraryService? service = IAppHost.TryGetService<ComponentLibraryService>();
            if (service == null || !service.Store.Enabled ||
                sourceContext is not ComponentInfo || sender is not ListBox listBox)
            {
                Hide();
                return;
            }

            if (listBox.ItemsSource is not System.Collections.IList items || items.Count == 0)
            {
                ShowOnEdge(LastItem(listBox), false);
                return;
            }

            Point position = e.GetPosition(listBox);
            // 只有鼠标确实落在组件栏范围内才显示；范围外一律隐藏，避免跑到另一边。
            if (position.X < 0 || position.Y < 0 ||
                position.X > listBox.Bounds.Width || position.Y > listBox.Bounds.Height)
            {
                Hide();
                return;
            }

            ListBoxItem? hovered = (listBox.GetVisualAt(position) as Control)?.FindAncestorOfType<ListBoxItem>();
            if (hovered?.DataContext is ComponentSettings hoveredItem && items.IndexOf(hoveredItem) >= 0)
            {
                bool before = e.GetPosition(hovered).X <= hovered.Bounds.Width / 2.0;
                ShowOnEdge(hovered, before);
                return;
            }

            ShowOnEdge(LastItem(listBox), false);
        }
        catch (Exception ex)
        {
            Log($"计算组件添加位置失败：{ex.Message}");
        }
    }

    private static ListBoxItem? LastItem(ListBox listBox)
    {
        ListBoxItem? last = null;
        foreach (object? item in listBox.Items)
        {
            if (item != null && listBox.ContainerFromItem(item) is ListBoxItem container)
            {
                last = container;
            }
        }

        return last;
    }

    /// <summary>用目标组件自身的单边边框画蓝杆，同平面且受滚动裁剪。</summary>
    private static void ShowOnEdge(ListBoxItem? target, bool before)
    {
        try
        {
            if (target == null)
            {
                Hide();
                return;
            }

            if (!ReferenceEquals(_marked, target) || _markedBefore != before)
            {
                ClearMark();
                _marked = target;
                _markedBefore = before;
            }

            target.BorderBrush = Blue;
            target.BorderThickness = before
                ? new Thickness(3, 0, 0, 0)
                : new Thickness(0, 0, 3, 0);
            _lastShown = Environment.TickCount64;
        }
        catch (Exception ex)
        {
            Log($"显示组件添加标记失败：{ex.Message}");
        }
    }

    private static void ClearMark()
    {
        try
        {
            if (_marked == null)
            {
                return;
            }

            _marked.ClearValue(TemplatedControl.BorderBrushProperty);
            _marked.ClearValue(TemplatedControl.BorderThicknessProperty);
            _marked = null;
        }
        catch (Exception ex)
        {
            Log($"清除组件添加标记失败：{ex.Message}");
            _marked = null;
        }
    }

    private static void Hide() => ClearMark();

    private static void Log(string message)
    {
        Console.WriteLine(LogPrefix + message);
    }
}
