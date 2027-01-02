using System.Text.Json;

namespace ClassIslandPlus.Core.PluginFolders;

/// <summary>
/// 「已安装插件文件夹」设置的持久化。损坏时备份为 .corrupt 并回退为默认设置。
/// 不依赖 ClassIsland 运行时，便于单元测试和未来版本迁移。
/// </summary>
public sealed class InstalledPluginFolderSettingsStore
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
    private InstalledPluginFolderSettings _settings = new();

    public InstalledPluginFolderSettingsStore(string filePath)
    {
        _filePath = filePath;
        _backupPath = filePath + ".bak";
        Load();
    }

    public string FilePath => _filePath;

    public string? LastError { get; private set; }

    public event EventHandler? Changed;

    /// <summary>当前设置的快照（线程安全）。</summary>
    public InstalledPluginFolderSettings Snapshot()
    {
        lock (_gate)
        {
            return new InstalledPluginFolderSettings
            {
                SchemaVersion = _settings.SchemaVersion,
                Enabled = _settings.Enabled,
                Folders = [.. _settings.Folders],
                Assignments = new Dictionary<string, string>(_settings.Assignments, StringComparer.Ordinal)
            };
        }
    }

    public IReadOnlyList<InstalledPluginFolder> Folders => Snapshot().Folders;

    public IReadOnlyDictionary<string, string> Assignments => Snapshot().Assignments;

    /// <summary>是否启用已安装插件文件夹增强。默认开启。</summary>
    public bool Enabled
    {
        get
        {
            lock (_gate)
            {
                return _settings.Enabled;
            }
        }
        set
        {
            bool changed;
            lock (_gate)
            {
                changed = _settings.Enabled != value;
                _settings.Enabled = value;
                if (changed)
                {
                    SaveCore();
                }
            }

            if (changed)
            {
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public string GetFolderId(string pluginId)
    {
        lock (_gate)
        {
            return _settings.Assignments.TryGetValue(pluginId, out string? id) ? id : "";
        }
    }

    /// <summary>新建一个文件夹，返回其 ID；名称为空时返回空字符串。</summary>
    public string AddFolder(string name)
    {
        name = (name ?? "").Trim();
        if (name.Length == 0)
        {
            return "";
        }

        string id = Guid.NewGuid().ToString("N");
        bool changed;
        lock (_gate)
        {
            _settings.Folders.Add(new InstalledPluginFolder(id, name));
            changed = true;
            SaveCore();
        }

        if (changed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }

        return id;
    }

    public void RenameFolder(string id, string name)
    {
        name = (name ?? "").Trim();
        if (name.Length == 0)
        {
            return;
        }

        bool changed = false;
        lock (_gate)
        {
            for (int i = 0; i < _settings.Folders.Count; i++)
            {
                if (string.Equals(_settings.Folders[i].Id, id, StringComparison.Ordinal))
                {
                    _settings.Folders[i] = new InstalledPluginFolder(id, name);
                    changed = true;
                    break;
                }
            }

            if (changed)
            {
                SaveCore();
            }
        }

        if (changed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>删除文件夹；其中的插件恢复为未分类。</summary>
    public void RemoveFolder(string id)
    {
        bool changed = false;
        lock (_gate)
        {
            int removed = _settings.Folders.RemoveAll(x => string.Equals(x.Id, id, StringComparison.Ordinal));
            string[] assigned = _settings.Assignments
                .Where(x => string.Equals(x.Value, id, StringComparison.Ordinal))
                .Select(x => x.Key)
                .ToArray();
            foreach (string pluginId in assigned)
            {
                _settings.Assignments.Remove(pluginId);
            }

            changed = removed > 0 || assigned.Length > 0;
            if (changed)
            {
                SaveCore();
            }
        }

        if (changed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>把插件归入文件夹；folderId 为空表示恢复未分类。</summary>
    public void Assign(string pluginId, string folderId)
    {
        if (string.IsNullOrWhiteSpace(pluginId))
        {
            return;
        }

        bool changed;
        lock (_gate)
        {
            bool exists = string.IsNullOrEmpty(folderId) ||
                          _settings.Folders.Any(x => string.Equals(x.Id, folderId, StringComparison.Ordinal));
            if (!exists)
            {
                return;
            }

            if (string.IsNullOrEmpty(folderId))
            {
                changed = _settings.Assignments.Remove(pluginId);
            }
            else if (_settings.Assignments.TryGetValue(pluginId, out string? current) &&
                     string.Equals(current, folderId, StringComparison.Ordinal))
            {
                changed = false;
            }
            else
            {
                _settings.Assignments[pluginId] = folderId;
                changed = true;
            }

            if (changed)
            {
                SaveCore();
            }
        }

        if (changed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public void Load()
    {
        lock (_gate)
        {
            LastError = null;
            if (!File.Exists(_filePath))
            {
                _settings = new InstalledPluginFolderSettings();
                return;
            }

            try
            {
                string json = File.ReadAllText(_filePath);
                InstalledPluginFolderSettings? loaded =
                    JsonSerializer.Deserialize<InstalledPluginFolderSettings>(json, SerializerOptions);
                _settings = Normalize(loaded);
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                LastError = $"设置文件损坏，已备份为 .corrupt 并恢复默认设置：{ex.Message}";
                TryBackupCorrupt();
                _settings = new InstalledPluginFolderSettings();
            }
        }
    }

    private static InstalledPluginFolderSettings Normalize(InstalledPluginFolderSettings? settings)
    {
        InstalledPluginFolderSettings result = settings ?? new();
        if (result.SchemaVersion < 1)
        {
            result.SchemaVersion = 1;
        }

        result.Folders = (result.Folders ?? [])
            .Where(x => !string.IsNullOrWhiteSpace(x.Id) && !string.IsNullOrWhiteSpace(x.Name))
            .GroupBy(x => x.Id, StringComparer.Ordinal)
            .Select(g => g.First())
            .ToList();
        result.Assignments = (result.Assignments ?? new Dictionary<string, string>())
            .Where(x => !string.IsNullOrWhiteSpace(x.Key))
            .ToDictionary(x => x.Key, x => x.Value ?? "", StringComparer.Ordinal);
        return result;
    }

    private void SaveCore()
    {
        try
        {
            string? directory = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string tmp = _filePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(_settings, SerializerOptions));
            if (File.Exists(_filePath))
            {
                File.Copy(_filePath, _backupPath, overwrite: true);
            }

            File.Move(tmp, _filePath, overwrite: true);
            LastError = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LastError = $"无法保存设置：{ex.Message}";
        }
    }

    private void TryBackupCorrupt()
    {
        try
        {
            File.Copy(_filePath, _filePath + ".corrupt", overwrite: true);
        }
        catch
        {
            // 备份失败不影响恢复默认设置。
        }
    }
}
