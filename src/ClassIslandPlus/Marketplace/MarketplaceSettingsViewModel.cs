using System.ComponentModel;
using System.Runtime.CompilerServices;
using Avalonia.Threading;
using ClassIslandPlus.Core.Marketplace;

namespace ClassIslandPlus.Marketplace;

/// <summary>插件市场增强设置页的视图模型。</summary>
public sealed class MarketplaceSettingsViewModel : INotifyPropertyChanged
{
    private readonly MarketplaceService _service;
    private string _statusMessage = "";
    private bool _isBusy;
    private double _progress;

    public MarketplaceSettingsViewModel(MarketplaceService service)
    {
        _service = service;
        _service.StateChanged += OnServiceStateChanged;
        RefreshStatus();
    }

    public MarketplaceSettingsStore Store => _service.Store;

    public string AboutUrl => MarketplaceService.AboutUrl;

    public string ProjectUrl => MarketplaceService.ProjectUrl;

    public string PluginCountText => $"当前已从网页插件源读取 {_service.Plugins.Count} 个插件（与官方源合并显示）。";

    public string StatusMessage
    {
        get => _statusMessage;
        private set
        {
            if (_statusMessage == value)
            {
                return;
            }

            _statusMessage = value;
            OnPropertyChanged();
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (_isBusy == value)
            {
                return;
            }

            _isBusy = value;
            OnPropertyChanged();
        }
    }

    public double Progress
    {
        get => _progress;
        private set
        {
            if (Math.Abs(_progress - value) < 0.01)
            {
                return;
            }

            _progress = value;
            OnPropertyChanged();
        }
    }

    public bool IsEnabled
    {
        get => Store.IsEnabled;
        set
        {
            if (Store.IsEnabled == value)
            {
                return;
            }

            Store.IsEnabled = value;
            OnPropertyChanged();
            if (value)
            {
                _ = RefreshAsync();
            }
            else
            {
                StatusMessage = "已关闭网页插件源增强。ClassIsland 会在下次刷新时只使用官方插件源。";
                _ = _service.RefreshAllSourcesAsync();
            }
        }
    }

    public int InstallModeIndex
    {
        get => (int)Store.InstallMode;
        set
        {
            MarketplaceInstallMode mode = (MarketplaceInstallMode)value;
            if (Store.InstallMode == mode)
            {
                return;
            }

            Store.InstallMode = mode;
            OnPropertyChanged();
        }
    }

    private void OnServiceStateChanged(object? sender, EventArgs e)
    {
        Dispatcher.UIThread.Post(RefreshStatus, DispatcherPriority.Background);
    }

    private void RefreshStatus()
    {
        if (!string.IsNullOrWhiteSpace(_service.StatusMessage))
        {
            StatusMessage = _service.StatusMessage;
        }

        OnPropertyChanged(nameof(PluginCountText));
        OnPropertyChanged(nameof(IsEnabled));
        OnPropertyChanged(nameof(InstallModeIndex));
        Progress = 0;
        IsBusy = _service.IsRefreshing;
    }

    /// <summary>手动刷新网页插件市场数据。</summary>
    public async Task RefreshAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        Progress = 0;
        StatusMessage = "正在从网页插件市场读取数据…";
        try
        {
            bool ok = await _service.RefreshAllSourcesAsync();
            StatusMessage = ok
                ? $"刷新成功：{_service.StatusMessage}"
                : $"刷新失败：{_service.StatusMessage}";
        }
        finally
        {
            IsBusy = false;
            OnPropertyChanged(nameof(PluginCountText));
        }
    }

    public void OpenWebsite()
    {
        _service.OpenWebsite();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
