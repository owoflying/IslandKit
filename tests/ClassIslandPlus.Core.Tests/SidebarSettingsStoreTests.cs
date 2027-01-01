using ClassIslandPlus.Core.Sidebar;
using Xunit;

namespace ClassIslandPlus.Core.Tests;

public class SidebarSettingsStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "cip-tests-" + Guid.NewGuid().ToString("N"));

    public SidebarSettingsStoreTests()
    {
        Directory.CreateDirectory(_directory);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch
        {
            // 清理失败不应让测试失败。
        }
    }

    private string FilePath => Path.Combine(_directory, "Sidebar.json");

    private SidebarSettingsStore NewStore() => new(FilePath, [SidebarPolicy.OwnPageId]);

    [Fact]
    public void Default_has_no_hidden_pages()
    {
        SidebarSettingsStore store = NewStore();
        store.Load();

        Assert.Empty(store.GetHiddenPageIds());
        Assert.Null(store.LastError);
    }

    [Fact]
    public void SetHidden_persists_and_reloads()
    {
        SidebarSettingsStore store = NewStore();
        store.Load();

        Assert.True(store.SetHidden("advanced", true));
        Assert.True(store.SetHidden("about", true));

        SidebarSettingsStore reloaded = NewStore();
        reloaded.Load();

        Assert.True(reloaded.IsHidden("advanced"));
        Assert.True(reloaded.IsHidden("about"));
        Assert.Equal(["about", "advanced"], reloaded.GetHiddenPageIds().OrderBy(x => x));
    }

    [Fact]
    public void Own_page_can_never_be_hidden()
    {
        SidebarSettingsStore store = NewStore();
        store.Load();

        Assert.False(store.SetHidden(SidebarPolicy.OwnPageId, true));
        Assert.False(store.IsHidden(SidebarPolicy.OwnPageId));
        Assert.Empty(store.GetHiddenPageIds());

        // 即使手工篡改文件，加载时也必须丢弃。
        File.WriteAllText(FilePath, $$"""{"SchemaVersion":1,"HiddenPageIds":["{{SidebarPolicy.OwnPageId}}"]}""");
        SidebarSettingsStore reloaded = NewStore();
        reloaded.Load();

        Assert.False(reloaded.IsHidden(SidebarPolicy.OwnPageId));
        Assert.Empty(reloaded.GetHiddenPageIds());
    }

    [Fact]
    public void Reset_clears_all_hidden_pages()
    {
        SidebarSettingsStore store = NewStore();
        store.Load();
        store.SetHidden("advanced", true);
        store.SetHidden("about", true);

        Assert.True(store.Reset());
        Assert.Empty(store.GetHiddenPageIds());
        Assert.False(store.Reset());
    }

    [Fact]
    public void Corrupt_file_falls_back_to_show_all_and_keeps_backup()
    {
        File.WriteAllText(FilePath, "{ this is not json");
        SidebarSettingsStore store = NewStore();
        store.Load();

        Assert.Empty(store.GetHiddenPageIds());
        Assert.NotNull(store.LastError);
        Assert.True(File.Exists(FilePath + ".corrupt"));
    }

    [Fact]
    public void Unknown_and_duplicate_ids_are_tolerated()
    {
        File.WriteAllText(
            FilePath,
            """{"SchemaVersion":1,"HiddenPageIds":["ghost.page","ghost.page","advanced"]}""");

        SidebarSettingsStore store = NewStore();
        store.Load();

        Assert.True(store.IsHidden("ghost.page"));
        Assert.True(store.IsHidden("advanced"));
        Assert.Equal(2, store.GetHiddenPageIds().Count);

        // 未知页面仍然可以取消隐藏。
        Assert.True(store.SetHidden("ghost.page", false));
        Assert.False(store.IsHidden("ghost.page"));
    }

    [Fact]
    public void Changed_event_fires_only_when_state_changes()
    {
        SidebarSettingsStore store = NewStore();
        store.Load();
        int events = 0;
        store.Changed += (_, _) => events++;

        store.SetHidden("advanced", true);
        store.SetHidden("advanced", true);
        store.SetHidden("advanced", false);

        Assert.Equal(2, events);
    }

    [Fact]
    public void Future_schema_version_is_read_without_error()
    {
        File.WriteAllText(FilePath, """{"SchemaVersion":99,"HiddenPageIds":["advanced"],"FutureField":true}""");
        SidebarSettingsStore store = NewStore();
        store.Load();

        Assert.True(store.IsHidden("advanced"));
        Assert.Null(store.LastError);
    }
}
