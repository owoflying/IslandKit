using ClassIslandPlus.Core.PluginFolders;
using Xunit;

namespace ClassIslandPlus.Core.Tests;

public class InstalledPluginFolderOrganizerTests
{
    private static readonly InstalledPluginEntry[] Plugins =
    [
        new("a", "插件 A", "描述甲"),
        new("b", "插件 B", "描述乙"),
        new("c", "插件 C", "描述丙")
    ];

    private static readonly InstalledPluginFolder[] Folders =
    [
        new("f1", "常用"),
        new("f2", "工具")
    ];

    [Fact]
    public void BuildGroups_assigns_plugins_and_keeps_uncategorized_last()
    {
        Dictionary<string, string> assignments = new() { ["a"] = "f1", ["b"] = "f2" };

        IReadOnlyList<InstalledPluginFolderGroup> groups =
            InstalledPluginFolderOrganizer.BuildGroups(Plugins, Folders, assignments, "", null);

        Assert.Equal(3, groups.Count);
        Assert.Equal("f1", groups[0].Key);
        Assert.Equal("a", Assert.Single(groups[0].Plugins).Id);
        Assert.Equal("f2", groups[1].Key);
        Assert.Equal("b", Assert.Single(groups[1].Plugins).Id);
        Assert.Equal(InstalledPluginFolderOrganizer.UncategorizedKey, groups[2].Key);
        Assert.Equal("c", Assert.Single(groups[2].Plugins).Id);
        Assert.False(groups[2].IsCustom);
    }

    [Fact]
    public void BuildGroups_ignores_assignments_to_missing_or_deleted_folder()
    {
        Dictionary<string, string> assignments = new() { ["a"] = "f1", ["b"] = "deleted", ["c"] = "f1" };

        IReadOnlyList<InstalledPluginFolderGroup> groups =
            InstalledPluginFolderOrganizer.BuildGroups(Plugins, Folders, assignments, "", null);

        Assert.Equal("a", groups[0].Plugins[0].Id);
        Assert.Equal("c", groups[0].Plugins[1].Id);
        Assert.Equal("b", Assert.Single(groups.Last().Plugins).Id);
    }

    [Fact]
    public void BuildGroups_filters_by_folder_and_uncategorized()
    {
        Dictionary<string, string> assignments = new() { ["a"] = "f1" };

        IReadOnlyList<InstalledPluginFolderGroup> onlyF1 =
            InstalledPluginFolderOrganizer.BuildGroups(Plugins, Folders, assignments, "", "f1");
        Assert.Single(onlyF1);
        Assert.Equal("f1", onlyF1[0].Key);

        IReadOnlyList<InstalledPluginFolderGroup> onlyUncategorized =
            InstalledPluginFolderOrganizer.BuildGroups(Plugins, Folders, assignments, "",
                InstalledPluginFolderOrganizer.UncategorizedKey);
        Assert.Single(onlyUncategorized);
        Assert.Equal(2, onlyUncategorized[0].Plugins.Count);
    }

    [Fact]
    public void BuildGroups_hides_empty_folders_while_filtering()
    {
        IReadOnlyList<InstalledPluginFolderGroup> groups =
            InstalledPluginFolderOrganizer.BuildGroups(Plugins, Folders, new Dictionary<string, string>(), "", "f1");

        Assert.Single(groups);
        Assert.Empty(groups[0].Plugins);
    }

    [Fact]
    public void BuildGroups_applies_keyword_across_fields()
    {
        Assert.Single(InstalledPluginFolderOrganizer.BuildGroups(
            Plugins, [], new Dictionary<string, string>(), "描述乙", null)[0].Plugins);
        Assert.Single(InstalledPluginFolderOrganizer.BuildGroups(
            Plugins, [], new Dictionary<string, string>(), "插件 B", null)[0].Plugins);
        Assert.Single(InstalledPluginFolderOrganizer.BuildGroups(
            Plugins, [], new Dictionary<string, string>(), "c", null)[0].Plugins);
    }

    [Fact]
    public void FilterPluginIds_honors_folder_and_keyword()
    {
        Dictionary<string, string> assignments = new() { ["a"] = "f1", ["b"] = "f2" };

        Assert.Equal(new[] { "a", "b", "c" }, InstalledPluginFolderOrganizer.FilterPluginIds(
            Plugins, Folders, assignments, "", null).OrderBy(x => x));
        Assert.Equal(new[] { "a" }, InstalledPluginFolderOrganizer.FilterPluginIds(
            Plugins, Folders, assignments, "", "f1"));
        Assert.Equal(new[] { "c" }, InstalledPluginFolderOrganizer.FilterPluginIds(
            Plugins, Folders, assignments, "", InstalledPluginFolderOrganizer.UncategorizedKey));
        Assert.Equal(new[] { "b" }, InstalledPluginFolderOrganizer.FilterPluginIds(
            Plugins, Folders, assignments, "描述乙", null));
    }
}

public class InstalledPluginFolderSettingsStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "islandkit-folders-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Default_has_no_folders_or_assignments()
    {
        InstalledPluginFolderSettingsStore store = new(Path.Combine(_dir, "settings.json"));

        Assert.Empty(store.Folders);
        Assert.Empty(store.Assignments);
        Assert.True(store.Enabled);
        Assert.Null(store.LastError);
    }

    [Fact]
    public void Enabled_switch_persists()
    {
        string path = Path.Combine(_dir, "settings.json");
        InstalledPluginFolderSettingsStore store = new(path);
        store.Enabled = false;
        Assert.False(store.Enabled);
        Assert.False(new InstalledPluginFolderSettingsStore(path).Enabled);

        // 构造函数已 Load，直接验证；再打开一个新实例确认。
        InstalledPluginFolderSettingsStore reloaded = new(path);
        reloaded.Load();
        reloaded.Enabled = true;
        Assert.True(new InstalledPluginFolderSettingsStore(path).Enabled);
    }

    [Fact]
    public void Add_rename_assign_remove_roundtrip()
    {
        string path = Path.Combine(_dir, "settings.json");
        InstalledPluginFolderSettingsStore store = new(path);
        string id = store.AddFolder("常用");
        Assert.False(string.IsNullOrEmpty(id));
        Assert.Equal("常用", Assert.Single(store.Folders).Name);
        Assert.Equal("", store.AddFolder("  "));

        store.RenameFolder(id, "常用工具");
        store.Assign("plugin.a", id);
        Assert.Equal(id, store.GetFolderId("plugin.a"));

        InstalledPluginFolderSettingsStore reloaded = new(path);
        Assert.Equal("常用工具", Assert.Single(reloaded.Folders).Name);
        Assert.Equal(id, reloaded.GetFolderId("plugin.a"));

        reloaded.RemoveFolder(id);
        Assert.Empty(reloaded.Folders);
        Assert.Equal("", reloaded.GetFolderId("plugin.a"));
        Assert.Empty(new InstalledPluginFolderSettingsStore(path).Assignments);
    }

    [Fact]
    public void Assign_to_unknown_folder_is_ignored()
    {
        InstalledPluginFolderSettingsStore store = new(Path.Combine(_dir, "settings.json"));
        store.Assign("plugin.a", "missing");
        Assert.Empty(store.Assignments);
    }

    [Fact]
    public void Corrupt_file_is_backed_up_and_defaults_restored()
    {
        Directory.CreateDirectory(_dir);
        string path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, "{ broken json");

        InstalledPluginFolderSettingsStore store = new(path);

        Assert.Empty(store.Folders);
        Assert.NotNull(store.LastError);
        Assert.True(File.Exists(path + ".corrupt"));
    }

    [Fact]
    public void Normalize_deduplicates_folder_ids_and_drops_invalid_entries()
    {
        Directory.CreateDirectory(_dir);
        string path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, """
        {"Folders":[{"Id":"f1","Name":"A"},{"Id":"f1","Name":"B"},{"Id":"","Name":"x"}],
         "Assignments":{"a":"f1","":"f1","b":null}}
        """);

        InstalledPluginFolderSettingsStore store = new(path);

        Assert.Single(store.Folders);
        Assert.Equal("A", store.Folders[0].Name);
        Assert.Equal(2, store.Assignments.Count);
        Assert.Equal("", store.GetFolderId("b"));
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); }
        catch { /* 清理失败不影响测试 */ }
    }
}
