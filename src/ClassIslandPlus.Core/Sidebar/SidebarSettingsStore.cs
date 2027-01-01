using System.Text.Json;

namespace ClassIslandPlus.Core.Sidebar;

/// <summary>
/// 负责侧边栏状态的加载、校验、持久化。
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
    private readonly HashSet<string> _collapsed = new(StringComparer.Ordinal);
    private readonly HashSet<string> _protectedIds;
    private readonly string _filePath;
    private readonly string _backupPath;

    /// <param name="filePath">设置文件路径。</param>
    /// <param name="protectedPageIds">永远不允许隐藏或折叠的页面 ID（本插件自己的设置页）。</param>
    public SidebarSettingsStore(string filePath, IEnumerable<string> protectedPageIds)
    {
        _filePath = filePath;
        _backupPath = filePath + ".bak";
        _protectedIds = new HashSet<string>(protectedPageIds ?? [], StringComparer.Ordinal)
        {
            // 防御性：调用方传入空集合也不能让本插件的管理页面失去保护。
            SidebarPolicy.OwnPageId,
            SidebarPolicy.ComponentLibraryPageId,
            SidebarPolicy.MarketplacePageId
        };
    }

    public string FilePath => _filePath;

    /// <summary>最近一次操作产生的错误信息，没有错误时为 null。</summary>
    public string? LastError { get; private set; }

    /// <summary>状态发生改变后触发。</summary>
    public event EventHandler? Changed;

    /// <summary>是否受保护、永远不允许隐藏或折叠。</summary>
    public bool IsProtected(string pageId) => _protectedIds.Contains(pageId);

    /// <summary>返回当前有效的隐藏页面 ID（受保护页面不会出现）。</summary>
    public IReadOnlyCollection<string> GetHiddenPageIds()
    {
        lock (_gate)
        {
            return _hidden.ToArray();
        }
    }

    /// <summary>返回当前有效的折叠页面 ID（受保护页面不会出现）。</summary>
    public IReadOnlyCollection<string> GetCollapsedPageIds()
    {
        lock (_gate)
        {
            return _collapsed.ToArray();
        }
    }

    public bool IsHidden(string pageId)
    {
        lock (_gate)
        {
            return !IsProtected(pageId) && _hidden.Contains(pageId);
        }
    }

    public bool IsCollapsed(string pageId)
    {
        lock (_gate)
        {
            return !IsProtected(pageId) && _collapsed.Contains(pageId);
        }
    }

    /// <summary>获取页面当前状态。受保护页面永远返回显示。</summary>
    public SidebarPageState GetState(string pageId)
    {
        lock (_gate)
        {
            if (IsProtected(pageId))
            {
                return SidebarPageState.Shown;
            }

            if (_hidden.Contains(pageId))
            {
                return SidebarPageState.Hidden;
            }

            return _collapsed.Contains(pageId)
                ? SidebarPageState.Collapsed
                : SidebarPageState.Shown;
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
            _collapsed.Clear();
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
                _collapsed.Clear();
                LastError = $"读取侧边栏设置失败，已回退为全部显示：{ex.Message}";
                TryBackupCorruptFile();
            }
        }
    }

    /// <summary>设置单个页面的状态。受保护页面只允许显示状态。</summary>
    public bool SetState(string pageId, SidebarPageState state)
    {
        if (string.IsNullOrWhiteSpace(pageId) || !Enum.IsDefined(state))
        {
            return false;
        }

        if (state != SidebarPageState.Shown && IsProtected(pageId))
        {
            return false;
        }

        bool changed;
        lock (_gate)
        {
            changed = ApplyState(pageId, state);
        }

        if (changed)
        {
            Save();
            Changed?.Invoke(this, EventArgs.Empty);
        }

        return changed;
    }

    /// <summary>修改单个页面的隐藏状态，受保护页面会被拒绝。</summary>
    public bool SetHidden(string pageId, bool hidden)
    {
        return SetState(pageId, hidden ? SidebarPageState.Hidden : SidebarPageState.Shown);
    }

    /// <summary>恢复全部侧边栏页面为显示状态。</summary>
    public bool Reset()
    {
        bool changed;
        lock (_gate)
        {
            changed = _hidden.Count > 0 || _collapsed.Count > 0;
            _hidden.Clear();
            _collapsed.Clear();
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
                    HiddenPageIds = _hidden.OrderBy(x => x, StringComparer.Ordinal).ToList(),
                    CollapsedPageIds = _collapsed.OrderBy(x => x, StringComparer.Ordinal).ToList()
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

    private bool ApplyState(string pageId, SidebarPageState state)
    {
        return state switch
        {
            SidebarPageState.Hidden => _hidden.Add(pageId) | _collapsed.Remove(pageId),
            SidebarPageState.Collapsed => _collapsed.Add(pageId) | _hidden.Remove(pageId),
            _ => _hidden.Remove(pageId) | _collapsed.Remove(pageId)
        };
    }

    private void ApplyLoaded(SidebarSettings settings)
    {
        if (settings.HiddenPageIds != null)
        {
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

        if (settings.CollapsedPageIds != null)
        {
            foreach (string id in settings.CollapsedPageIds)
            {
                if (string.IsNullOrWhiteSpace(id) || IsProtected(id) || _hidden.Contains(id))
                {
                    continue;
                }

                _collapsed.Add(id);
            }
        }
    }

    private static void Migrate(SidebarSettings settings)
    {
        // SchemaVersion 1 只有 HiddenPageIds，读取后 CollapsedPageIds 为空即可。
        // SchemaVersion 2 起支持折叠状态。
        if (settings.SchemaVersion < SidebarSettings.CurrentSchemaVersion)
        {
            settings.SchemaVersion = SidebarSettings.CurrentSchemaVersion;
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
