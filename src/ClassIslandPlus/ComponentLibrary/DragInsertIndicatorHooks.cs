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
/// 跟随鼠标的「+ 添加」胶囊由 ClassIsland 自带的拖拽预览负责，本功能只负责定位竖杆。
///
/// 通过 Harmony 给两套 <c>...DropHandler.Validate</c>（DragOver 时调用）加后置补丁，
/// 按与原生 <c>GetTargetIndex</c> 相同的规则计算插入位置；竖杆直接作为目标
/// ListBoxItem 的 Adorner，由 Avalonia 自行对齐到组件边缘，不会画到组件内部。
/// 找不到关键 API 时降级为不生效。
/// </summary>
public static class DragInsertIndicatorHooks
{
    private const string LogPrefix = "[IslandKit] ";
    private const string EditModeHandlerTypeName = "ClassIsland.Controls.EditMode.EditableComponentsListBoxDropHandler";
    private const string SettingsHandlerTypeName = "ClassIsland.Views.SettingPages.ComponentsSettingsPageDropHandler";

    /// <summary>最后一次 DragOver 时间；超过这个时间没有更新就自动隐藏。</summary>
    private const int AutoHideMs = 160;

    private static bool _installed;
    private static Border? _indicator;
    private static AdornerLayer? _layer;
    private static Control? _adorned;
    private static long _lastShown;
    private static DispatcherTimer? _timer;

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
            if (_indicator != null && _indicator.IsVisible &&
                Environment.TickCount64 - _lastShown > AutoHideMs)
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

            foreach (string name in new[] { "Execute", "Drop", "Enter", "Leave", "Over" })
            {
                MethodInfo? m = AccessTools.Method(handlerType, name);
                if (m == null)
                {
                    continue;
                }

                // DragOver/Validate 负责显示；其余生命周期方法负责隐藏。
                bool hideOnCall = !string.Equals(name, "Over", StringComparison.Ordinal);
                if (hideOnCall && !string.Equals(name, "Enter", StringComparison.Ordinal))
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
                ShowOnEdge(listBox, null, false);
                return;
            }

            Point position = e.GetPosition(listBox);
            ListBoxItem? hovered = (listBox.GetVisualAt(position) as Control)?.FindAncestorOfType<ListBoxItem>();
            if (hovered?.DataContext is ComponentSettings hoveredItem && items.IndexOf(hoveredItem) >= 0)
            {
                // 与原生规则一致：鼠标在组件左半边 → 插到它前面；右半边 → 插到它后面。
                bool before = e.GetPosition(hovered).X <= hovered.Bounds.Width / 2.0;
                ShowOnEdge(listBox, hovered, before);
                return;
            }

            ShowOnEdge(listBox, LastContainer(listBox), false);
        }
        catch (Exception ex)
        {
            Log($"计算组件添加位置失败：{ex.Message}");
        }
    }

    private static Control? LastContainer(ListBox listBox)
    {
        Control? last = null;
        foreach (object? item in listBox.Items)
        {
            if (item != null && listBox.ContainerFromItem(item) is Control container)
            {
                last = container;
            }
        }

        return last;
    }

    /// <summary>把蓝杆贴到目标组件的左/右边缘，即两个组件之间的分界处。</summary>
    private static void ShowOnEdge(ListBox listBox, Control? target, bool before)
    {
        try
        {
            Border indicator = EnsureIndicator();
            Control adorned = target ?? listBox;
            AdornerLayer? layer = AdornerLayer.GetAdornerLayer(adorned);
            if (layer == null)
            {
                Hide();
                return;
            }

            if (!ReferenceEquals(_layer, layer) || !ReferenceEquals(_adorned, adorned))
            {
                RemoveFromLayer();
                _layer = layer;
                _adorned = adorned;
                AdornerLayer.SetAdornedElement(indicator, adorned);
                AdornerLayer.SetIsClipEnabled(indicator, false);
                if (!layer.Children.Contains(indicator))
                {
                    layer.Children.Add(indicator);
                }
            }

            // 直接由 AdornerLayer 对齐到目标组件边界：Left 或 Right，绝不落在组件内部。
            indicator.HorizontalAlignment = target == null
                ? Avalonia.Layout.HorizontalAlignment.Right
                : before
                    ? Avalonia.Layout.HorizontalAlignment.Left
                    : Avalonia.Layout.HorizontalAlignment.Right;
            indicator.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Stretch;
            indicator.Margin = new Thickness(-2, 2, -2, 2);
            indicator.RenderTransform = null;
            indicator.IsVisible = true;
            _lastShown = Environment.TickCount64;
        }
        catch (Exception ex)
        {
            Log($"显示组件添加标记失败：{ex.Message}");
        }
    }

    private static Border EnsureIndicator()
    {
        if (_indicator != null)
        {
            return _indicator;
        }

        _indicator = new Border
        {
            Width = 3,
            CornerRadius = new CornerRadius(1.5),
            Background = new SolidColorBrush(Color.Parse("#0078D4")),
            IsHitTestVisible = false,
            ZIndex = 100
        };
        return _indicator;
    }

    private static void RemoveFromLayer()
    {
        try
        {
            if (_indicator != null && _layer != null && _layer.Children.Contains(_indicator))
            {
                _layer.Children.Remove(_indicator);
            }
        }
        catch
        {
            // 移除失败不影响后续隐藏。
        }
    }

    private static void Hide()
    {
        try
        {
            if (_indicator == null)
            {
                return;
            }

            _indicator.IsVisible = false;
            RemoveFromLayer();
            AdornerLayer.SetAdornedElement(_indicator, null);
            _layer = null;
            _adorned = null;
        }
        catch (Exception ex)
        {
            Log($"隐藏组件添加标记失败：{ex.Message}");
        }
    }

    private static void Log(string message)
    {
        Console.WriteLine(LogPrefix + message);
    }
}
