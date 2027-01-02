using System.Reflection;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ClassIsland.Shared;
using HarmonyLib;

namespace ClassIslandPlus.ComponentLibrary;

/// <summary>
/// 补回旧版 ClassIsland 的「组件添加指示器」：拖动组件库组件到主界面组件栏时，
/// 在会插入的两个组件之间亮起一根蓝色竖杆，表示松手后组件会插入到该位置。
///
/// 直接 patch 两套 <c>...DropHandler.GetTargetIndex</c>（原生计算插入位置的方法），
/// 用其返回的 index 得出插入边界，因此位置与"松手会插入到哪"完全一致；
/// 蓝杆用目标 ListBoxItem 的单边 BorderBrush/BorderThickness 画在组件边缘，与组件
/// 处于同一平面、受滚动区域裁剪，不会透出或跑到另一边。
///
/// 清理采用「每次全量清理组件栏所有项的边框」而非记住单个对象，避免虚拟化容器
/// 复用导致残留；配合 Drop/Execute 后置补丁、DragEnded 事件与超时兜底，松手即清除。
/// </summary>
public static class DragInsertIndicatorHooks
{
    private const string LogPrefix = "[IslandKit] ";
    private const string EditModeHandlerTypeName = "ClassIsland.Controls.EditMode.EditableComponentsListBoxDropHandler";
    private const string SettingsHandlerTypeName = "ClassIsland.Views.SettingPages.ComponentsSettingsPageDropHandler";

    private const int AutoHideMs = 160;

    private static bool _installed;
    private static ListBox? _lastListBox;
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
            // 先 patch 定位方法（最关键），失败不影响后续清理补丁。
            int patched = 0;
            foreach (string typeName in new[] { EditModeHandlerTypeName, SettingsHandlerTypeName })
            {
                patched += PatchGetTargetIndex(typeName,
                    "dragindicator." + (typeName == EditModeHandlerTypeName ? "editmode" : "settings"));
                PatchCleanupMethods(typeName,
                    "dragindicator.cleanup." + (typeName == EditModeHandlerTypeName ? "editmode" : "settings"));
            }
            if (patched == 0)
            {
                Log("找不到组件栏的插入位置计算方法，已跳过添加指示器。");
                return;
            }

            SubscribeDragEnded();
            PatchDragEnd();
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
            if (_lastListBox != null && Environment.TickCount64 - _lastShown > AutoHideMs)
            {
                Hide();
            }
        });
        _timer.Start();
    }

    private static int PatchGetTargetIndex(string typeName, string harmonyId)
    {
        try
        {
            Type? handlerType = AccessTools.TypeByName(typeName);
            MethodInfo? getIndex = handlerType == null ? null : AccessTools.Method(handlerType, "GetTargetIndex");
            if (getIndex == null)
            {
                return 0;
            }

            new Harmony("classislandplus.components." + harmonyId).Patch(
                getIndex,
                postfix: new HarmonyMethod(typeof(DragInsertIndicatorHooks), nameof(GetTargetIndexPostfix)));
            return 1;
        }
        catch (Exception ex)
        {
            Log($"接入 {typeName} 定位方法失败：{ex.Message}");
            return 0;
        }
    }

    private static void PatchCleanupMethods(string typeName, string harmonyId)
    {
        Type? handlerType = AccessTools.TypeByName(typeName);
        if (handlerType == null)
        {
            return;
        }

        foreach (string name in new[] { "Execute", "Drop", "Leave" })
        {
            try
            {
                // AccessTools.DeclaredMethod 只取本类实现，避免 Harmony 拒绝 patch 基类虚方法声明。
                MethodInfo? m = AccessTools.DeclaredMethod(handlerType, name)
                                ?? AccessTools.Method(handlerType, name);
                if (m == null || m.DeclaringType != handlerType)
                {
                    continue;
                }

                new Harmony("classislandplus.components." + harmonyId + "." + name.ToLowerInvariant()).Patch(
                    m,
                    postfix: new HarmonyMethod(typeof(DragInsertIndicatorHooks), nameof(ClearPostfix)));
            }
            catch (Exception ex)
            {
                Log($"接入 {typeName}.{name} 清理补丁失败：{ex.Message}");
            }
        }
    }

    /// <summary>
    /// GetTargetIndex 的 postfix：完全复用原生算出的插入位置。
    /// index 为插入点前一个组件的下标，found=false 表示追加到末尾。
    /// </summary>
    private static void GetTargetIndexPostfix(object[] __args, object __result)
    {
        try
        {
            LogDebug("GetTargetIndex 被调用");
            ComponentLibraryService? service = IAppHost.TryGetService<ComponentLibraryService>();
            if (service == null || !service.Store.Enabled ||
                __args.Length < 3 || __args[0] is not ListBox listBox ||
                __args[2] is not System.Collections.IList items)
            {
                Hide();
                return;
            }

            // __result 是 (int index, bool found) ValueTuple 的装箱值。
            FieldInfo? indexField = __result.GetType().GetField("Item1");
            FieldInfo? foundField = __result.GetType().GetField("Item2");
            if (indexField == null || foundField == null)
            {
                Hide();
                return;
            }

            int index = (int)(indexField.GetValue(__result) ?? -1);
            bool found = (bool)(foundField.GetValue(__result) ?? false);
            int insertAt = found ? index + 1 : items.Count;

            // 每次先全量清理，避免容器复用与生命周期遗漏造成残留。
            ClearAll(listBox);
            _lastListBox = listBox;

            ListBoxItem? target;
            bool before;
            object? next = insertAt >= 0 && insertAt < items.Count ? items[insertAt] : null;
            if (insertAt < items.Count && insertAt >= 0 && next != null)
            {
                // 插入到该组件之前 → 蓝杆画在它的左边缘。
                target = listBox.ContainerFromItem(next) as ListBoxItem;
                before = true;
            }
            else
            {
                // 追加到末尾 → 蓝杆画在最后一个组件的右边缘。
                target = LastItem(listBox);
                before = false;
            }

            if (target == null)
            {
                return;
            }

            target.BorderBrush = Blue;
            target.BorderThickness = before
                ? new Avalonia.Thickness(3, 0, 0, 0)
                : new Avalonia.Thickness(0, 0, 3, 0);
            _lastShown = Environment.TickCount64;
        }
        catch (Exception ex)
        {
            Log($"定位组件添加标记失败：{ex.Message}");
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

    /// <summary>清理组件栏内所有 ListBoxItem 的蓝杆（含虚拟化复用后的新容器）。</summary>
    private static void ClearAll(ListBox? listBox)
    {
        if (listBox == null)
        {
            return;
        }

        try
        {
            foreach (ListBoxItem item in listBox.GetVisualDescendants().OfType<ListBoxItem>())
            {
                item.ClearValue(TemplatedControl.BorderBrushProperty);
                item.ClearValue(TemplatedControl.BorderThicknessProperty);
            }

            foreach (object? item in listBox.Items)
            {
                if (item != null && listBox.ContainerFromItem(item) is ListBoxItem container)
                {
                    container.ClearValue(TemplatedControl.BorderBrushProperty);
                    container.ClearValue(TemplatedControl.BorderThicknessProperty);
                }
            }
        }
        catch (Exception ex)
        {
            Log($"清理组件添加标记失败：{ex.Message}");
        }
    }

    /// <summary>
    /// patch ManagedDragDropService.End()：拖拽结束（成功/取消/丢回组件库）时必然调用，
    /// 对应"拖动的东西消失"这一刻，保证指示器立即清除。
    /// </summary>
    private static void PatchDragEnd()
    {
        try
        {
            Type? serviceType = AccessTools.TypeByName(
                "Avalonia.Xaml.Interactions.DragAndDrop.ManagedDragDropService");
            MethodInfo? end = serviceType == null ? null : AccessTools.Method(serviceType, "End");
            if (end != null)
            {
                new Harmony("classislandplus.components.dragindicator.end").Patch(
                    end,
                    postfix: new HarmonyMethod(typeof(DragInsertIndicatorHooks), nameof(ClearPostfix)));
            }
        }
        catch (Exception ex)
        {
            Log($"接入拖放结束方法失败：{ex.Message}");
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
            if (instance == null || ended == null)
            {
                return;
            }

            // 该事件是 Action?（无参数），直接按真实委托类型订阅。
            Action onEnded = () => Hide();
            if (ended.EventHandlerType == typeof(Action))
            {
                ended.AddEventHandler(instance, onEnded);
            }
        }
        catch (Exception ex)
        {
            Log($"订阅拖动结束事件失败：{ex.Message}");
        }
    }

    private static void ClearPostfix()
    {
        LogDebug("ClearPostfix");
        Hide();
    }

    private static void Hide()
    {
        ClearAll(_lastListBox);
        _lastListBox = null;
    }

    private static void LogDebug(string message)
    {
        try
        {
            string path = Path.Combine(
                ClassIsland.Core.CommonDirectories.AppConfigPath, "Plugins", "classislandplus", "DragIndicator.log");
            string? folder = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(folder);
            }

            File.AppendAllText(path, $"{DateTime.Now:HH:mm:ss.fff} {message}{Environment.NewLine}");
        }
        catch
        {
            // 日志失败不影响功能。
        }
    }

    private static void Log(string message)
    {
        Console.WriteLine(LogPrefix + message);
        LogDebug(message);
    }
}
