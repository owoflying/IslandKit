using System.Text.Json;

namespace ClassIslandPlus.Core.Components;

/// <summary>
/// 负责组件库文件夹设置的加载、校验、持久化。
/// 不依赖 ClassIsland 运行时，便于单元测试和未来复用。
/// </summary>
public sealed class ComponentLibrarySettingsStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        PropertyNameCaseInsensitive = true
    };

    private readonly object _gate = new();
    private readonly string _filePath;
    private readonly string _backupPath;
    private readonly List<ComponentFolderDefinition> _folders = [];
    private readonly Dictionary<string, string> _assignments = new(StringComparer.Ordinal);
    private bool _enabled = true;

    public ComponentLibrarySettingsStore(string filePath)
    {
        _filePath = filePath;
        _backupPath = filePath + ".bak";
    }

    public string FilePath => _filePath;

    /// <summary>最近一次操作产生的错误信息，没有错误时为 null。</summary>
    public string? LastError { get; private set; }

    /// <summary>设置发生改变后触发。</summary>
    public event EventHandler? Changed;

    /// <summary>是否启用组件库增强。默认开启。</summary>
    public bool Enabled
    {
        get
        {
            lock (_gate)
            {
                return _enabled;
            }
        }
        set
        {
            bool changed;
            lock (_gate)
            {
                changed = _enabled != value;
                _enabled = value;
                if (changed)
                {
                    Save();
                }
            }

            if (changed)
            {
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    /// <summary>按创建顺序返回文件夹。</summary>
    public IReadOnlyList<ComponentFolderDefinition> GetFolders()
    {
        lock (_gate)
        {
            return _folders
                .Select(x => new ComponentFolderDefinition { Id = x.Id, Name = x.Name })
                .ToArray();
        }
    }

    /// <summary>返回组件被手动指定的文件夹 ID；没有指定时返回 null。</summary>
    public string? GetAssignedFolderId(string componentId)
    {
        if (string.IsNullOrWhiteSpace(componentId))
        {
            return null;
        }

        lock (_gate)
        {
            return _assignments.TryGetValue(componentId, out string? folderId) &&
                   _folders.Any(x => string.Equals(x.Id, folderId, StringComparison.Ordinal))
                ? folderId
                : null;
        }
    }

    /// <summary>返回所有有效的组件 ID → 文件夹 ID 映射。</summary>
    public IReadOnlyDictionary<string, string> GetAssignments()
    {
        lock (_gate)
        {
            Dictionary<string, string> copy = new(StringComparer.Ordinal);
            foreach (KeyValuePair<string, string> pair in _assignments)
            {
                if (_folders.Any(x => string.Equals(x.Id, pair.Value, StringComparison.Ordinal)))
                {
                    copy[pair.Key] = pair.Value;
                }
            }

            return copy;
        }
    }

    /// <summary>创建文件夹。名称为空或重复时拒绝。</summary>
    public string? AddFolder(string name)
    {
        string trimmed = name.Trim();
        if (trimmed.Length == 0)
        {
            return null;
        }

        string id;
        lock (_gate)
        {
            if (_folders.Any(x => string.Equals(x.Name, trimmed, StringComparison.OrdinalIgnoreCase)))
            {
                return null;
            }

            id = "folder-" + Guid.NewGuid().ToString("N");
            _folders.Add(new ComponentFolderDefinition { Id = id, Name = trimmed });
        }

        SaveAndNotify();
        return id;
    }

    /// <summary>重命名文件夹。</summary>
    public bool RenameFolder(string folderId, string name)
    {
        string trimmed = name.Trim();
        if (string.IsNullOrWhiteSpace(folderId) || trimmed.Length == 0)
        {
            return false;
        }

        bool changed;
        lock (_gate)
        {
            ComponentFolderDefinition? folder =
                _folders.FirstOrDefault(x => string.Equals(x.Id, folderId, StringComparison.Ordinal));
            if (folder == null || string.Equals(folder.Name, trimmed, StringComparison.Ordinal))
            {
                return false;
            }

            if (_folders.Any(x =>
                    !string.Equals(x.Id, folderId, StringComparison.Ordinal) &&
                    string.Equals(x.Name, trimmed, StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }

            folder.Name = trimmed;
            changed = true;
        }

        if (changed)
        {
            SaveAndNotify();
        }

        return changed;
    }

    /// <summary>删除文件夹，原本属于它的组件恢复按插件自动归类。</summary>
    public bool RemoveFolder(string folderId)
    {
        if (string.IsNullOrWhiteSpace(folderId))
        {
            return false;
        }

        bool changed;
        lock (_gate)
        {
            int removed = _folders.RemoveAll(x => string.Equals(x.Id, folderId, StringComparison.Ordinal));
            if (removed == 0)
            {
                return false;
            }

            foreach (string componentId in _assignments
                         .Where(x => string.Equals(x.Value, folderId, StringComparison.Ordinal))
                         .Select(x => x.Key)
                         .ToArray())
            {
                _assignments.Remove(componentId);
            }

            changed = true;
        }

        if (changed)
        {
            SaveAndNotify();
        }

        return changed;
    }

    /// <summary>把组件放入指定文件夹；folderId 为 null 时清除手动归类。</summary>
    public bool Assign(string componentId, string? folderId)
    {
        if (string.IsNullOrWhiteSpace(componentId))
        {
            return false;
        }

        bool changed;
        lock (_gate)
        {
            if (folderId == null)
            {
                changed = _assignments.Remove(componentId);
            }
            else if (!_folders.Any(x => string.Equals(x.Id, folderId, StringComparison.Ordinal)))
            {
                return false;
            }
            else
            {
                changed = !_assignments.TryGetValue(componentId, out string? existing) ||
                          !string.Equals(existing, folderId, StringComparison.Ordinal);
                if (changed)
                {
                    _assignments[componentId] = folderId;
                }
            }
        }

        if (changed)
        {
            SaveAndNotify();
        }

        return changed;
    }

    /// <summary>
    /// 加载设置。文件损坏时备份并回退为空设置（组件全部按插件自动归类）。
    /// </summary>
    public void Load()
    {
        lock (_gate)
        {
            LastError = null;
            _folders.Clear();
            _assignments.Clear();
            _enabled = true;
            if (!File.Exists(_filePath))
            {
                return;
            }

            try
            {
                string json = File.ReadAllText(_filePath);
                ComponentLibrarySettings? settings =
                    JsonSerializer.Deserialize<ComponentLibrarySettings>(json, SerializerOptions);
                if (settings == null)
                {
                    throw new JsonException("设置文件为空。");
                }

                HashSet<string> ids = new(StringComparer.Ordinal);
                _enabled = settings.Enabled;
                foreach (ComponentFolderDefinition folder in settings.Folders ?? [])
                {
                    if (folder == null || string.IsNullOrWhiteSpace(folder.Id) ||
                        string.IsNullOrWhiteSpace(folder.Name) || !ids.Add(folder.Id))
                    {
                        continue;
                    }

                    _folders.Add(new ComponentFolderDefinition { Id = folder.Id, Name = folder.Name.Trim() });
                }

                foreach (KeyValuePair<string, string> pair in settings.Assignments ?? [])
                {
                    if (string.IsNullOrWhiteSpace(pair.Key) || string.IsNullOrWhiteSpace(pair.Value) ||
                        !ids.Contains(pair.Value))
                    {
                        continue;
                    }

                    _assignments[pair.Key] = pair.Value;
                }
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
            {
                _folders.Clear();
                _assignments.Clear();
                _enabled = true;
                LastError = $"读取组件库文件夹设置失败，已回退为按插件自动归类：{ex.Message}";
                TryBackupCorruptFile();
            }
        }
    }

    /// <summary>把当前设置写入磁盘。写入失败不抛异常，记录在 LastError。</summary>
    public bool Save()
    {
        lock (_gate)
        {
            try
            {
                string? directory = Path.GetDirectoryName(_filePath);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                ComponentLibrarySettings settings = new()
                {
                    SchemaVersion = ComponentLibrarySettings.CurrentSchemaVersion,
                    Enabled = _enabled,
                    Folders = _folders
                        .Select(x => new ComponentFolderDefinition { Id = x.Id, Name = x.Name })
                        .ToList(),
                    Assignments = _assignments
                        .OrderBy(x => x.Key, StringComparer.Ordinal)
                        .ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal)
                };

                string json = JsonSerializer.Serialize(settings, SerializerOptions);
                string tempPath = _filePath + ".tmp";
                File.WriteAllText(tempPath, json);

                if (File.Exists(_filePath))
                {
                    File.Copy(_filePath, _backupPath, overwrite: true);
                }

                File.Move(tempPath, _filePath, overwrite: true);
                LastError = null;
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                LastError = $"保存组件库文件夹设置失败：{ex.Message}";
                return false;
            }
        }
    }

    private void SaveAndNotify()
    {
        Save();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void TryBackupCorruptFile()
    {
        try
        {
            File.Copy(_filePath, _filePath + ".corrupt", overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 备份失败不影响回退逻辑。
        }
    }
}
