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

    [Fact]
    public void Collapsed_state_persists_and_reloads()
    {
        SidebarSettingsStore store = NewStore();
        store.Load();

        Assert.True(store.SetState("advanced", SidebarPageState.Collapsed));

        SidebarSettingsStore reloaded = NewStore();
        reloaded.Load();

        Assert.True(reloaded.IsCollapsed("advanced"));
        Assert.False(reloaded.IsHidden("advanced"));
        Assert.Equal(SidebarPageState.Collapsed, reloaded.GetState("advanced"));
        Assert.Equal(["advanced"], reloaded.GetCollapsedPageIds());
    }

    [Fact]
    public void Changing_state_keeps_hidden_and_collapsed_mutually_exclusive()
    {
        SidebarSettingsStore store = NewStore();
        store.Load();

        store.SetState("advanced", SidebarPageState.Hidden);
        store.SetState("advanced", SidebarPageState.Collapsed);

        Assert.Equal(SidebarPageState.Collapsed, store.GetState("advanced"));
        Assert.Empty(store.GetHiddenPageIds());
        Assert.Equal(["advanced"], store.GetCollapsedPageIds());

        store.SetState("advanced", SidebarPageState.Hidden);

        Assert.Equal(SidebarPageState.Hidden, store.GetState("advanced"));
        Assert.Empty(store.GetCollapsedPageIds());
    }

    [Fact]
    public void Schema1_configuration_loads_as_shown_and_hidden_only()
    {
        File.WriteAllText(
            FilePath,
            """{"SchemaVersion":1,"HiddenPageIds":["advanced"]}""");

        SidebarSettingsStore store = NewStore();
        store.Load();

        Assert.Null(store.LastError);
        Assert.Equal(SidebarPageState.Hidden, store.GetState("advanced"));
        Assert.Equal(SidebarPageState.Shown, store.GetState("about"));
        Assert.Empty(store.GetCollapsedPageIds());
    }

    [Fact]
    public void Protected_page_cannot_be_collapsed()
    {
        SidebarSettingsStore store = NewStore();
        store.Load();

        Assert.False(store.SetState(SidebarPolicy.OwnPageId, SidebarPageState.Collapsed));
        Assert.False(store.SetState(SidebarPolicy.OwnPageId, SidebarPageState.Hidden));
        Assert.Equal(SidebarPageState.Shown, store.GetState(SidebarPolicy.OwnPageId));
    }

    [Fact]
    public void Only_sidebar_management_page_is_protected()
    {
        SidebarSettingsStore store = NewStore();
        store.Load();

        Assert.True(store.IsProtected(SidebarPolicy.OwnPageId));
        Assert.False(store.IsProtected(SidebarPolicy.ComponentLibraryPageId));
        Assert.False(store.IsProtected(SidebarPolicy.MarketplacePageId));
    }

    [Fact]
    public void Other_plugin_pages_can_be_hidden_and_collapsed()
    {
        SidebarSettingsStore store = NewStore();
        store.Load();

        Assert.True(store.SetState(SidebarPolicy.ComponentLibraryPageId, SidebarPageState.Hidden));
        Assert.True(store.SetState(SidebarPolicy.MarketplacePageId, SidebarPageState.Collapsed));
        Assert.Equal(SidebarPageState.Hidden, store.GetState(SidebarPolicy.ComponentLibraryPageId));
        Assert.Equal(SidebarPageState.Collapsed, store.GetState(SidebarPolicy.MarketplacePageId));
        Assert.False(store.SetState(SidebarPolicy.OwnPageId, SidebarPageState.Hidden));
        Assert.False(store.SetState(SidebarPolicy.OwnPageId, SidebarPageState.Collapsed));
        Assert.Equal(SidebarPageState.Shown, store.GetState(SidebarPolicy.OwnPageId));
    }

    [Fact]
    public void Tampered_file_cannot_hide_management_entry_but_other_pages_keep_states()
    {
        File.WriteAllText(
            FilePath,
            $$"""{"SchemaVersion":2,"HiddenPageIds":["{{SidebarPolicy.OwnPageId}}","{{SidebarPolicy.MarketplacePageId}}"],"CollapsedPageIds":["{{SidebarPolicy.OwnPageId}}"]}""");

        SidebarSettingsStore store = NewStore();
        store.Load();

        Assert.Equal(SidebarPageState.Shown, store.GetState(SidebarPolicy.OwnPageId));
        Assert.Equal(SidebarPageState.Hidden, store.GetState(SidebarPolicy.MarketplacePageId));
        Assert.Equal(["classislandplus.marketplace"], store.GetHiddenPageIds());
        Assert.Empty(store.GetCollapsedPageIds());
    }

    [Fact]
    public void Grouped_page_ids_are_recognised()
    {
        Assert.True(SidebarPolicy.IsGroupedPage(SidebarPolicy.ComponentLibraryPageId));
        Assert.True(SidebarPolicy.IsGroupedPage(SidebarPolicy.MarketplacePageId));
        Assert.True(SidebarPolicy.IsGroupedPage(SidebarPolicy.PluginFoldersPageId));
        Assert.False(SidebarPolicy.IsGroupedPage(SidebarPolicy.OwnPageId));
        Assert.False(SidebarPolicy.IsGroupedPage("advanced"));
        Assert.False(SidebarPolicy.IsGroupedPage(""));
        Assert.False(SidebarPolicy.IsGroupedPage(null!));
        Assert.Equal("classislandplus.group", SidebarPolicy.PlusGroupId);
        Assert.Equal("IslandKit", SidebarPolicy.PlusGroupName);
    }

    [Fact]
    public void Tampered_file_cannot_collapse_or_hide_protected_page()
    {
        File.WriteAllText(
            FilePath,
            $$"""{"SchemaVersion":2,"HiddenPageIds":["{{SidebarPolicy.OwnPageId}}"],"CollapsedPageIds":["{{SidebarPolicy.OwnPageId}}"]}""");

        SidebarSettingsStore store = NewStore();
        store.Load();

        Assert.Equal(SidebarPageState.Shown, store.GetState(SidebarPolicy.OwnPageId));
        Assert.Empty(store.GetHiddenPageIds());
        Assert.Empty(store.GetCollapsedPageIds());
    }

    [Fact]
    public void Hidden_wins_when_id_appears_in_both_lists()
    {
        File.WriteAllText(
            FilePath,
            """{"SchemaVersion":2,"HiddenPageIds":["advanced"],"CollapsedPageIds":["advanced","about"]}""");

        SidebarSettingsStore store = NewStore();
        store.Load();

        Assert.Equal(SidebarPageState.Hidden, store.GetState("advanced"));
        Assert.Equal(SidebarPageState.Collapsed, store.GetState("about"));
        Assert.Equal(["about"], store.GetCollapsedPageIds());
    }

    [Fact]
    public void Reset_clears_both_hidden_and_collapsed_states()
    {
        SidebarSettingsStore store = NewStore();
        store.Load();
        store.SetState("advanced", SidebarPageState.Collapsed);
        store.SetState("about", SidebarPageState.Hidden);

        Assert.True(store.Reset());
        Assert.Empty(store.GetHiddenPageIds());
        Assert.Empty(store.GetCollapsedPageIds());
        Assert.Equal(SidebarPageState.Shown, store.GetState("advanced"));
        Assert.Equal(SidebarPageState.Shown, store.GetState("about"));
        Assert.False(store.Reset());
    }
}
