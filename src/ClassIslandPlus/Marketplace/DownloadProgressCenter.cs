using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using FluentAvalonia.UI.Controls;

namespace ClassIslandPlus.Marketplace;

/// <summary>
/// 下载进度弹窗中心：把所有正在进行的插件下载汇总到一个弹窗里，
/// 逐项显示插件名、下载源与进度；用户点击「取消下载」会取消所有进行中的下载。
/// 没有可用 UI 时静默降级，不影响下载本身。
/// </summary>
internal sealed class DownloadProgressCenter
{
    public static DownloadProgressCenter Instance { get; } = new();

    private readonly object _gate = new();
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private ContentDialog? _dialog;
    private StackPanel? _panel;

    private DownloadProgressCenter()
    {
    }

    internal sealed class Entry
    {
        public required string Key { get; init; }
        public required string Name { get; init; }
        public required Action Cancel { get; init; }
        public Control? Row { get; set; }
        public TextBlock? SourceText { get; set; }
        public TextBlock? StatusText { get; set; }
        public ProgressBar? Bar { get; set; }
    }

    /// <summary>登记一项正在进行的下载。</summary>
    internal DownloadUiHandle Add(string key, string pluginName, Action cancel)
    {
        Entry entry = new() { Key = key, Name = pluginName, Cancel = cancel };
        lock (_gate)
        {
            _entries[key] = entry;
        }

        EnsureDialog();
        return new DownloadUiHandle(this, entry);
    }

    private List<Entry> Snapshot()
    {
        lock (_gate)
        {
            return _entries.Values.ToList();
        }
    }

    private void EnsureDialog()
    {
        if (Avalonia.Application.Current == null)
        {
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            lock (_gate)
            {
                if (_entries.Count == 0)
                {
                    return;
                }

                if (_dialog == null)
                {
                    StartDialogOnUi();
                    return;
                }

                // 弹窗已在显示：为后来新增的下载补上进度行。
                foreach (Entry entry in _entries.Values)
                {
                    if (entry.Row == null && _panel != null)
                    {
                        AddRowOnUi(entry, _panel);
                    }
                }
            }
        }, DispatcherPriority.Background);
    }

    private void StartDialogOnUi()
    {
        StackPanel panel = new() { Spacing = 12, MinWidth = 460 };
        ContentDialog dialog = new()
        {
            Title = "正在下载插件",
            Content = new ScrollViewer { MaxHeight = 380, Content = panel },
            CloseButtonText = "取消下载",
            DefaultButton = ContentDialogButton.Close
        };

        lock (_gate)
        {
            _dialog = dialog;
            _panel = panel;
        }

        foreach (Entry entry in Snapshot())
        {
            AddRowOnUi(entry, panel);
        }

        _ = ShowDialogAsync(dialog);
    }

    private async Task ShowDialogAsync(ContentDialog dialog)
    {
        try
        {
            await dialog.ShowAsync();
        }
        catch
        {
            // 已有其它弹窗或窗口已关闭时忽略，下载继续进行。
        }

        bool wasCurrent;
        lock (_gate)
        {
            wasCurrent = ReferenceEquals(_dialog, dialog);
            if (wasCurrent)
            {
                _dialog = null;
                _panel = null;
            }
        }

        if (wasCurrent)
        {
            // 弹窗被用户关闭（取消下载）时，取消剩余的全部下载。
            CancelAll();
        }
    }

    private static void AddRowOnUi(Entry entry, StackPanel panel)
    {
        StackPanel texts = new() { Spacing = 2 };
        TextBlock name = new() { Text = entry.Name, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        TextBlock source = new() { Text = "正在测速并选择最快的下载源…", FontSize = 12, Opacity = 0.8, TextWrapping = TextWrapping.Wrap };
        TextBlock status = new() { Text = "", FontSize = 12, Opacity = 0.65, TextWrapping = TextWrapping.Wrap };
        ProgressBar bar = new() { Minimum = 0, Maximum = 100, Value = 0, Height = 6 };
        texts.Children.Add(name);
        texts.Children.Add(source);
        texts.Children.Add(bar);
        texts.Children.Add(status);
        Border row = new() { Padding = new Avalonia.Thickness(0, 4, 0, 4), Child = texts };

        entry.Row = row;
        entry.SourceText = source;
        entry.StatusText = status;
        entry.Bar = bar;
        panel.Children.Add(row);
    }

    private void Update(Entry entry, string? source, string? status, double? progress)
    {
        if (Avalonia.Application.Current == null)
        {
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            if (source != null && entry.SourceText != null)
            {
                entry.SourceText.Text = source;
            }

            if (status != null && entry.StatusText != null)
            {
                entry.StatusText.Text = status;
            }

            if (progress.HasValue && entry.Bar != null && !double.IsNaN(progress.Value))
            {
                entry.Bar.Value = Math.Clamp(progress.Value, 0, 100);
            }
        });
    }

    private void RemoveEntry(Entry entry)
    {
        lock (_gate)
        {
            if (_entries.TryGetValue(entry.Key, out Entry? current) && ReferenceEquals(current, entry))
            {
                _entries.Remove(entry.Key);
            }
        }

        if (Avalonia.Application.Current == null)
        {
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            lock (_gate)
            {
                if (_panel != null && entry.Row != null)
                {
                    _panel.Children.Remove(entry.Row);
                }

                if (_entries.Count == 0 && _dialog != null)
                {
                    try { _dialog.Hide(); }
                    catch { /* 已关闭 */ }
                }
            }
        });
    }

    private void CancelAll()
    {
        foreach (Entry entry in Snapshot())
        {
            try
            {
                entry.Cancel();
            }
            catch
            {
                // 单项取消失败不影响其它下载。
            }
        }
    }

    internal sealed class DownloadUiHandle : IDisposable
    {
        private readonly DownloadProgressCenter _center;
        private readonly Entry _entry;
        private bool _disposed;

        public DownloadUiHandle(DownloadProgressCenter center, Entry entry)
        {
            _center = center;
            _entry = entry;
        }

        public void SetSource(string text)
        {
            _center.Update(_entry, text, null, null);
        }

        public void SetProgress(double value, string? status = null)
        {
            _center.Update(_entry, null, status, value);
        }

        public void Complete()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _center.RemoveEntry(_entry);
        }

        public void Dispose() => Complete();
    }
}
