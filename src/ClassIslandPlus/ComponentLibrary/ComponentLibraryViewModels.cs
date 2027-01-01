using System.ComponentModel;
using ClassIsland.Core.Attributes;
using ClassIslandPlus.Core.Components;
using FluentAvalonia.UI.Controls;

namespace ClassIslandPlus.ComponentLibrary;

/// <summary>“归类到”下拉框的一个选项。Id 为 null 表示恢复按插件自动归类。</summary>
public sealed record ComponentFolderOption(string? Id, string Name);

/// <summary>组件库里的单条组件。</summary>
public sealed class ComponentLibraryItemViewModel : INotifyPropertyChanged
{
    private readonly Action<ComponentLibraryItemViewModel, ComponentFolderOption> _onFolderChanged;
    private readonly bool _showAddButton;
    private ComponentFolderOption _selectedFolder;

    public ComponentLibraryItemViewModel(
        ComponentEntry entry,
        ComponentInfo? componentInfo,
        IReadOnlyList<ComponentFolderOption> folderOptions,
        ComponentFolderOption selectedFolder,
        bool showAddButton,
        Action<ComponentLibraryItemViewModel, ComponentFolderOption> onFolderChanged)
    {
        Entry = entry;
        ComponentInfo = componentInfo;
        FolderOptions = folderOptions;
        _selectedFolder = selectedFolder;
        _showAddButton = showAddButton;
        _onFolderChanged = onFolderChanged;
    }

    public ComponentEntry Entry { get; }

    public ComponentInfo? ComponentInfo { get; }

    public string Id => Entry.Id;

    public string Name => Entry.Name;

    public string Description => Entry.Description;

    public string SourceName => Entry.SourceName;

    public IconSource? IconSource => ComponentInfo?.IconSource;

    public IReadOnlyList<ComponentFolderOption> FolderOptions { get; }

    public bool ShowAddButton => _showAddButton && ComponentInfo?.ComponentType != null;

    public ComponentFolderOption SelectedFolder
    {
        get => _selectedFolder;
        set
        {
            if (value == null || ReferenceEquals(_selectedFolder, value) ||
                string.Equals(_selectedFolder.Id, value.Id, StringComparison.Ordinal))
            {
                return;
            }

            _selectedFolder = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedFolder)));
            _onFolderChanged(this, value);
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>组件库里的一个文件夹分组。</summary>
public sealed class ComponentLibraryGroupViewModel : INotifyPropertyChanged
{
    private bool _isExpanded;
    private bool _isRenaming;
    private string _editName;

    public ComponentLibraryGroupViewModel(
        ComponentGroup group,
        IEnumerable<ComponentLibraryItemViewModel> items,
        bool isExpanded,
        Action<ComponentLibraryGroupViewModel, bool>? expansionChanged = null)
    {
        Key = group.Key;
        Name = group.Name;
        IsCustom = group.IsCustom;
        Items = [.. items];
        _isExpanded = isExpanded;
        _editName = group.Name;
        ExpansionChanged = expansionChanged;
    }

    public string Key { get; }

    public string Name { get; }

    public bool IsCustom { get; }

    public bool IsAuto => !IsCustom;

    public IList<ComponentLibraryItemViewModel> Items { get; }

    public bool HasItems => Items.Count > 0;

    public bool IsEmpty => Items.Count == 0;

    public Action<ComponentLibraryGroupViewModel, bool>? ExpansionChanged { get; }

    public string SummaryText => IsCustom
        ? $"{Items.Count} 个组件 · 自定义文件夹"
        : $"{Items.Count} 个组件 · 按来源插件自动归类";

    public string EmptyFolderText => "这个文件夹里还没有组件；右键组件，或点组件上的“⋯”，把它归类到这里。";

    public bool IsRenaming
    {
        get => _isRenaming;
        set
        {
            if (_isRenaming == value)
            {
                return;
            }

            _isRenaming = value;
            if (value)
            {
                _editName = Name;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(EditName)));
            }

            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsRenaming)));
        }
    }

    public string EditName
    {
        get => _editName;
        set
        {
            string text = value ?? "";
            if (_editName == text)
            {
                return;
            }

            _editName = text;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(EditName)));
        }
    }

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded == value)
            {
                return;
            }

            _isExpanded = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsExpanded)));
            ExpansionChanged?.Invoke(this, value);
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
