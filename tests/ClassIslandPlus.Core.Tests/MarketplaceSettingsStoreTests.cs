using System.Text.Json;
using ClassIslandPlus.Core.Marketplace;
using Xunit;

namespace ClassIslandPlus.Core.Tests;

public class MarketplaceSettingsStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "cip-mp-tests-" + Guid.NewGuid().ToString("N"));
    private readonly string _filePath;

    public MarketplaceSettingsStoreTests()
    {
        Directory.CreateDirectory(_directory);
        _filePath = Path.Combine(_directory, "Marketplace.json");
    }

    public void Dispose()
    {
        try { Directory.Delete(_directory, true); } catch { /* ignore */ }
    }

    [Fact]
    public void Defaults_are_disabled_and_auto()
    {
        MarketplaceSettingsStore store = new(_filePath);

        Assert.False(store.IsEnabled);
        Assert.False(store.DisclaimerAccepted);
        Assert.Equal(MarketplaceInstallMode.Auto, store.InstallMode);
        Assert.Null(store.LastError);
    }

    [Fact]
    public void Changes_persist_across_instances()
    {
        MarketplaceSettingsStore store = new(_filePath)
        {
            IsEnabled = true,
            DisclaimerAccepted = true,
            InstallMode = MarketplaceInstallMode.Direct
        };

        Assert.True(File.Exists(_filePath));

        MarketplaceSettingsStore reloaded = new(_filePath);
        Assert.True(reloaded.IsEnabled);
        Assert.True(reloaded.DisclaimerAccepted);
        Assert.Equal(MarketplaceInstallMode.Direct, reloaded.InstallMode);
        Assert.Equal(1, reloaded.Snapshot().SchemaVersion);
    }

    [Fact]
    public void Changed_event_fires_only_on_real_changes()
    {
        MarketplaceSettingsStore store = new(_filePath);
        int count = 0;
        store.Changed += (_, _) => count++;

        store.IsEnabled = true;
        store.IsEnabled = true;
        store.InstallMode = MarketplaceInstallMode.Direct;

        Assert.Equal(2, count);
    }

    [Fact]
    public void Backup_is_created_on_second_save()
    {
        MarketplaceSettingsStore store = new(_filePath);
        store.IsEnabled = true;
        store.DisclaimerAccepted = true;

        Assert.True(File.Exists(_filePath + ".bak"));
        string backup = File.ReadAllText(_filePath + ".bak");
        Assert.Contains("\"Enabled\": true", backup);
    }

    [Fact]
    public void Corrupt_file_is_backed_up_and_defaults_restored()
    {
        File.WriteAllText(_filePath, "{ this is not json");

        MarketplaceSettingsStore store = new(_filePath);

        Assert.False(store.IsEnabled);
        Assert.NotNull(store.LastError);
        Assert.Contains("corrupt", store.LastError);
        Assert.True(File.Exists(_filePath + ".corrupt"));
    }

    [Fact]
    public void Unknown_install_mode_normalises_to_auto()
    {
        File.WriteAllText(_filePath, """{"SchemaVersion":1,"InstallMode":99,"Enabled":true}""");

        MarketplaceSettingsStore store = new(_filePath);

        Assert.Equal(MarketplaceInstallMode.Auto, store.InstallMode);
        Assert.True(store.IsEnabled);
    }

    [Fact]
    public void Snapshot_is_independent_copy()
    {
        MarketplaceSettingsStore store = new(_filePath) { IsEnabled = true };
        MarketplaceSettings snapshot = store.Snapshot();
        snapshot.Enabled = false;

        Assert.True(store.IsEnabled);
    }

    [Fact]
    public void File_contains_expected_schema()
    {
        MarketplaceSettingsStore store = new(_filePath) { IsEnabled = true };
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(_filePath));
        JsonElement root = document.RootElement;

        Assert.Equal(1, root.GetProperty("SchemaVersion").GetInt32());
        Assert.True(root.GetProperty("Enabled").GetBoolean());
        Assert.Equal(0, root.GetProperty("InstallMode").GetInt32());
    }
}
