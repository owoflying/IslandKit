using System.Text.Json;

namespace ClassIslandPlus.Core.Sidebar;

/// <summary>
/// 负责侧边栏隐藏设置的加载、校验、持久化。
/// 不依赖 ClassIsland 运行时，便于单元测试和未来复用。
/// </summary>
public sealed class SidebarSettingsStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        PropertyNameCaseInsensitive = true
    };

    private readonly object _gate = new();
    private readonly HashSet<string> _hidden = new(StringComparer.Ordinal);
    private readonly HashSet<string> _protectedIds;
    private readonly string _filePath;
    private readonly string _backupPath;

    /// <param name="filePath">设置文件路径。</param>
    /// <param name="protectedPageIds">永远不允许隐藏的页面 ID（本插件自己的设置页）。</param>
    public SidebarSettingsStore(string filePath, IEnumerable<string> protectedPageIds)
    {
        _filePath = filePath;
        _backupPath = filePath + ".bak";
        _protectedIds = new HashSet<string>(protectedPageIds ?? [], StringComparer.Ordinal)
        {
            // 防御性：调用方传入空集合也不能让本插件页面失去保护。
            SidebarPolicy.OwnPageId
        };
    }

    public string FilePath => _filePath;

    /// <summary>最近一次操作产生的错误信息，没有错误时为 null。</summary>
    public string? LastError { get; private set; }

    /// <summary>隐藏设置发生改变后触发。</summary>
    public event EventHandler? Changed;

    /// <summary>是否受保护、永远不允许隐藏。</summary>
    public bool IsProtected(string pageId) => _protectedIds.Contains(pageId);

    /// <summary>返回当前有效的隐藏页面 ID（受保护页面不会出现）。</summary>
    public IReadOnlyCollection<string> GetHiddenPageIds()
    {
        lock (_gate)
        {
            return _hidden.ToArray();
        }
    }

    public bool IsHidden(string pageId)
    {
        lock (_gate)
        {
            return !IsProtected(pageId) && _hidden.Contains(pageId);
        }
    }

    /// <summary>
    /// 加载设置。文件损坏时备份并回退到“全部显示”，避免应用无法启动。
    /// </summary>
    public void Load()
    {
        lock (_gate)
        {
            LastError = null;
            _hidden.Clear();
            if (!File.Exists(_filePath))
            {
                return;
            }

            try
            {
                string json = File.ReadAllText(_filePath);
                SidebarSettings? settings = JsonSerializer.Deserialize<SidebarSettings>(json, SerializerOptions);
                if (settings == null)
                {
                    throw new JsonException("设置文件为空。");
                }

                Migrate(settings);
                ApplyLoaded(settings);
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
            {
                _hidden.Clear();
                LastError = $"读取侧边栏设置失败，已回退为全部显示：{ex.Message}";
                TryBackupCorruptFile();
            }
        }
    }

    /// <summary>修改单个页面的隐藏状态，受保护页面会被拒绝。</summary>
    public bool SetHidden(string pageId, bool hidden)
    {
        if (string.IsNullOrWhiteSpace(pageId))
        {
            return false;
        }

        if (hidden && IsProtected(pageId))
        {
            return false;
        }

        bool changed;
        lock (_gate)
        {
            changed = hidden ? _hidden.Add(pageId) : _hidden.Remove(pageId);
        }

        if (changed)
        {
            Save();
            Changed?.Invoke(this, EventArgs.Empty);
        }

        return changed;
    }

    /// <summary>隐藏一组页面，自动跳过受保护页面；返回实际改变的页面 ID。</summary>
    public IReadOnlyList<string> SetHiddenMany(IEnumerable<string> pageIds, bool hidden)
    {
        List<string> changed = [];
        lock (_gate)
        {
            foreach (string pageId in pageIds)
            {
                if (string.IsNullOrWhiteSpace(pageId) || (hidden && IsProtected(pageId)))
                {
                    continue;
                }

                bool modified = hidden ? _hidden.Add(pageId) : _hidden.Remove(pageId);
                if (modified)
                {
                    changed.Add(pageId);
                }
            }
        }

        if (changed.Count > 0)
        {
            Save();
            Changed?.Invoke(this, EventArgs.Empty);
        }

        return changed;
    }

    /// <summary>恢复全部侧边栏页面。</summary>
    public bool Reset()
    {
        bool changed;
        lock (_gate)
        {
            changed = _hidden.Count > 0;
            _hidden.Clear();
        }

        if (changed)
        {
            Save();
            Changed?.Invoke(this, EventArgs.Empty);
        }

        return changed;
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

                SidebarSettings settings = new()
                {
                    SchemaVersion = SidebarSettings.CurrentSchemaVersion,
                    HiddenPageIds = _hidden.OrderBy(x => x, StringComparer.Ordinal).ToList()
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
                LastError = $"保存侧边栏设置失败：{ex.Message}";
                return false;
            }
        }
    }

    private void ApplyLoaded(SidebarSettings settings)
    {
        if (settings.HiddenPageIds == null)
        {
            return;
        }

        foreach (string id in settings.HiddenPageIds)
        {
            if (string.IsNullOrWhiteSpace(id) || IsProtected(id))
            {
                // 曾经写入的非法/受保护 ID 直接丢弃，绝不隐藏本插件页面。
                continue;
            }

            _hidden.Add(id);
        }
    }

    private static void Migrate(SidebarSettings settings)
    {
        // SchemaVersion 1 是当前版本。未来可在此按版本升级旧字段。
        if (settings.SchemaVersion < 1)
        {
            settings.SchemaVersion = 1;
        }
    }

    private void TryBackupCorruptFile()
    {
        try
        {
            string corruptPath = _filePath + ".corrupt";
            File.Copy(_filePath, corruptPath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 备份失败不影响回退逻辑。
        }
    }
}
