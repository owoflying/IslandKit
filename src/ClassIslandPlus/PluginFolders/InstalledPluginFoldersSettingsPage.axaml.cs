using System.ComponentModel;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Interactivity;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Enums.SettingsWindow;
using ClassIslandPlus.Core.PluginFolders;
using ClassIslandPlus.Core.Sidebar;
using FluentAvalonia.UI.Controls;

namespace ClassIslandPlus.PluginFolders;

/// <summary>已安装插件文件夹的设置页面。</summary>
[Group(SidebarPolicy.PlusGroupId)]
[SettingsPageInfo(
    SidebarPolicy.PluginFoldersPageId,
    "已安装插件文件夹",
    "\ue8b7",
    "\ue8b8",
    SettingsPageCategory.External)]
public partial class InstalledPluginFoldersSettingsPage : SettingsPageBase
{
    private readonly ViewModel _viewModel;

    public InstalledPluginFoldersSettingsPage(InstalledPluginFolderService service)
    {
        InitializeComponent();
        _viewModel = new ViewModel(service);
        DataContext = _viewModel;
    }

    private void AddFolderButton_OnClick(object? sender, RoutedEventArgs e)
    {
        string name = NewFolderBox.Text?.Trim() ?? "";
        if (name.Length == 0)
        {
            _viewModel.StatusMessage = "请输入文件夹名称。";
            return;
        }

        string id = _viewModel.Service.Store.AddFolder(name);
        if (string.IsNullOrEmpty(id))
        {
            _viewModel.StatusMessage = "新建文件夹失败。";
            return;
        }

        NewFolderBox.Text = "";
        _viewModel.StatusMessage = $"已新建文件夹「{name}」。";
        _viewModel.Refresh();
    }

    private async void RenameFolderButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string id })
        {
            return;
        }

        string? current = _viewModel.Service.Store.Folders
            .FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.Ordinal))?.Name;
        if (current == null)
        {
            return;
        }

        try
        {
            ContentDialog dialog = new()
            {
                Title = "重命名文件夹",
                Content = new TextBox { Text = current, Watermark = "文件夹名称" },
                PrimaryButtonText = "保存",
                CloseButtonText = "取消",
                DefaultButton = ContentDialogButton.Primary
            };
            ContentDialogResult result = await dialog.ShowAsync();
            if (result == ContentDialogResult.Primary &&
                dialog.Content is TextBox box && !string.IsNullOrWhiteSpace(box.Text))
            {
                _viewModel.Service.Store.RenameFolder(id, box.Text.Trim());
                _viewModel.StatusMessage = "文件夹已重命名。";
                _viewModel.Refresh();
            }
        }
        catch
        {
            _viewModel.StatusMessage = "重命名失败。";
        }
    }

    private void RemoveFolderButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id })
        {
            _viewModel.Service.Store.RemoveFolder(id);
            _viewModel.StatusMessage = "文件夹已删除，其中的插件恢复为未分类。";
            _viewModel.Refresh();
        }
    }

    /// <summary>设置页视图模型。</summary>
    public sealed class ViewModel : INotifyPropertyChanged
    {
        private readonly InstalledPluginFolderService _service;
        private string _keyword = "";
        private string _statusMessage = "";

        public ViewModel(InstalledPluginFolderService service)
        {
            _service = service;
            _service.Store.Changed += (_, _) => Refresh();
            Refresh();
        }

        public InstalledPluginFolderService Service => _service;

        public IReadOnlyList<FolderRow> Folders { get; private set; } = [];

        public IReadOnlyList<PluginRow> PluginRows { get; private set; } = [];

        public string Keyword
        {
            get => _keyword;
            set
            {
                if (_keyword == value)
                {
                    return;
                }

                _keyword = value;
                OnPropertyChanged();
                Refresh();
            }
        }

        public string StatusMessage
        {
            get => _statusMessage;
            set
            {
                if (_statusMessage == value)
                {
                    return;
                }

                _statusMessage = value;
                OnPropertyChanged();
            }
        }

        public void Refresh()
        {
            IReadOnlyList<InstalledPluginFolder> folders = _service.Store.Folders;
            IReadOnlyDictionary<string, string> assignments = _service.Store.Assignments;
            IReadOnlyList<InstalledPluginEntry> plugins = _service.GetInstalledPlugins();
            string keyword = _keyword.Trim();

            Folders = folders.Select(f => new FolderRow(
                f.Id, f.Name, $"{assignments.Count(x => string.Equals(x.Value, f.Id, StringComparison.Ordinal))} 个插件"))
                .ToList();

            List<FolderChoice> choices =
            [
                new("", "未分类"),
                .. folders.Select(f => new FolderChoice(f.Id, f.Name))
            ];

            PluginRows = plugins
                .Where(x => keyword.Length == 0 ||
                            x.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                            x.Id.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                            x.Description.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                .Select(x =>
                {
                    string assigned = assignments.TryGetValue(x.Id, out string? id) &&
                                      folders.Any(f => string.Equals(f.Id, id, StringComparison.Ordinal))
                        ? id
                        : "";
                    return new PluginRow(_service, x.Id, x.Name, choices,
                        choices.FirstOrDefault(c => string.Equals(c.Id, assigned, StringComparison.Ordinal)) ?? choices[0]);
                })
                .ToList();

            OnPropertyChanged(nameof(Folders));
            OnPropertyChanged(nameof(PluginRows));
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }

    public sealed record FolderRow(string Id, string Name, string CountText);

    public sealed record FolderChoice(string Id, string Name);

    /// <summary>一行的插件归类状态。</summary>
    public sealed class PluginRow : INotifyPropertyChanged
    {
        private readonly InstalledPluginFolderService _service;
        private FolderChoice _selectedChoice;

        public PluginRow(InstalledPluginFolderService service, string id, string name,
            IReadOnlyList<FolderChoice> choices, FolderChoice selectedChoice)
        {
            _service = service;
            Id = id;
            Name = name;
            Choices = choices;
            _selectedChoice = selectedChoice;
        }

        public string Id { get; }
        public string Name { get; }
        public IReadOnlyList<FolderChoice> Choices { get; }

        public FolderChoice SelectedChoice
        {
            get => _selectedChoice;
            set
            {
                if (ReferenceEquals(_selectedChoice, value) ||
                    string.Equals(_selectedChoice.Id, value.Id, StringComparison.Ordinal))
                {
                    return;
                }

                _selectedChoice = value;
                _service.Store.Assign(Id, value.Id);
                OnPropertyChanged();
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
