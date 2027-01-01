using System.Text.Json;

namespace ClassIslandPlus.Core.Marketplace;

/// <summary>
/// 插件市场增强设置的持久化。损坏时备份为 .corrupt 并回退为默认设置。
/// 不依赖 ClassIsland 运行时。
/// </summary>
public sealed class MarketplaceSettingsStore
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

    public MarketplaceSettingsStore(string filePath)
    {
        _filePath = filePath;
        _backupPath = filePath + ".bak";
        Load();
    }

    public string FilePath => _filePath;

    public string? LastError { get; private set; }

    public event EventHandler? Changed;

    private MarketplaceSettings _settings = new();

    public bool IsEnabled
    {
        get { lock (_gate) { return _settings.Enabled; } }
        set => Update(x => x.Enabled = value);
    }

    public bool DisclaimerAccepted
    {
        get { lock (_gate) { return _settings.DisclaimerAccepted; } }
        set => Update(x => x.DisclaimerAccepted = value);
    }

    public MarketplaceInstallMode InstallMode
    {
        get { lock (_gate) { return _settings.InstallMode; } }
        set => Update(x => x.InstallMode = value);
    }

    public MarketplaceSettings Snapshot()
    {
        lock (_gate)
        {
            return new MarketplaceSettings
            {
                SchemaVersion = _settings.SchemaVersion,
                Enabled = _settings.Enabled,
                InstallMode = _settings.InstallMode,
                DisclaimerAccepted = _settings.DisclaimerAccepted
            };
        }
    }

    private void Update(Action<MarketplaceSettings> mutation)
    {
        bool changed;
        lock (_gate)
        {
            MarketplaceSettings before = SnapshotCore();
            mutation(_settings);
            changed = !AreEqual(before, _settings);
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

    private static bool AreEqual(MarketplaceSettings a, MarketplaceSettings b)
    {
        return a.SchemaVersion == b.SchemaVersion &&
               a.Enabled == b.Enabled &&
               a.InstallMode == b.InstallMode &&
               a.DisclaimerAccepted == b.DisclaimerAccepted;
    }

    private MarketplaceSettings SnapshotCore()
    {
        return new MarketplaceSettings
        {
            SchemaVersion = _settings.SchemaVersion,
            Enabled = _settings.Enabled,
            InstallMode = _settings.InstallMode,
            DisclaimerAccepted = _settings.DisclaimerAccepted
        };
    }

    /// <summary>重新从磁盘加载。</summary>
    public void Load()
    {
        lock (_gate)
        {
            LastError = null;
            if (!File.Exists(_filePath))
            {
                _settings = new MarketplaceSettings();
                return;
            }

            try
            {
                string json = File.ReadAllText(_filePath);
                MarketplaceSettings? loaded = JsonSerializer.Deserialize<MarketplaceSettings>(json, SerializerOptions);
                _settings = Normalize(loaded);
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                LastError = $"设置文件损坏，已备份为 .corrupt 并恢复默认设置：{ex.Message}";
                TryBackupCorrupt();
                _settings = new MarketplaceSettings();
            }
        }
    }

    private static MarketplaceSettings Normalize(MarketplaceSettings? settings)
    {
        MarketplaceSettings result = settings ?? new MarketplaceSettings();
        if (result.SchemaVersion < 1)
        {
            result.SchemaVersion = 1;
        }

        if (!Enum.IsDefined(result.InstallMode))
        {
            result.InstallMode = MarketplaceInstallMode.Auto;
        }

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
