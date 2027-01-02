using ClassIslandPlus.Core.Components;
using Xunit;

namespace ClassIslandPlus.Core.Tests;

public class ComponentLibrarySettingsStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "cip-comp-tests-" + Guid.NewGuid().ToString("N"));

    public ComponentLibrarySettingsStoreTests()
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

    private string FilePath => Path.Combine(_directory, "ComponentLibrary.json");

    private ComponentLibrarySettingsStore NewStore()
    {
        ComponentLibrarySettingsStore store = new(FilePath);
        store.Load();
        return store;
    }

    [Fact]
    public void Default_has_no_folders_or_assignments()
    {
        ComponentLibrarySettingsStore store = NewStore();

        Assert.Empty(store.GetFolders());
        Assert.Null(store.GetAssignedFolderId("anything"));
        Assert.True(store.Enabled);
        Assert.Null(store.LastError);
    }

    [Fact]
    public void Enabled_switch_persists_and_does_not_change_folders()
    {
        ComponentLibrarySettingsStore store = NewStore();
        string? folderId = store.AddFolder("常用");
        Assert.NotNull(folderId);

        store.Enabled = false;
        Assert.False(store.Enabled);

        ComponentLibrarySettingsStore reloaded = NewStore();
        Assert.False(reloaded.Enabled);
        Assert.Single(reloaded.GetFolders());
        Assert.Equal("常用", reloaded.GetFolders()[0].Name);

        reloaded.Enabled = true;
        Assert.True(NewStore().Enabled);
    }

    [Fact]
    public void Corrupt_file_falls_back_to_enabled()
    {
        File.WriteAllText(FilePath, "{ broken json");
        ComponentLibrarySettingsStore store = NewStore();

        Assert.True(store.Enabled);
        Assert.NotNull(store.LastError);
    }

    [Fact]
    public void Folders_and_assignments_persist_and_reload()
    {
        ComponentLibrarySettingsStore store = NewStore();
        string? folderId = store.AddFolder("常用");
        Assert.NotNull(folderId);
        Assert.True(store.Assign("component-a", folderId));

        ComponentLibrarySettingsStore reloaded = NewStore();

        Assert.Equal(["常用"], reloaded.GetFolders().Select(x => x.Name));
        Assert.Equal(folderId, reloaded.GetAssignedFolderId("component-a"));
        Assert.Null(reloaded.GetAssignedFolderId("component-b"));
    }

    [Fact]
    public void AddFolder_rejects_blank_and_duplicate_names()
    {
        ComponentLibrarySettingsStore store = NewStore();

        Assert.Null(store.AddFolder("  "));
        Assert.NotNull(store.AddFolder("常用"));
        Assert.Null(store.AddFolder("常用"));
        Assert.Null(store.AddFolder(" 常用 "));
        Assert.Single(store.GetFolders());
    }

    [Fact]
    public void RenameFolder_updates_name_and_rejects_duplicates()
    {
        ComponentLibrarySettingsStore store = NewStore();
        string? first = store.AddFolder("一");
        string? second = store.AddFolder("二");

        Assert.True(store.RenameFolder(first!, "第一"));
        Assert.Equal("第一", store.GetFolders().First(x => x.Id == first).Name);

        Assert.False(store.RenameFolder(first!, "二"));
        Assert.Equal("第一", store.GetFolders().First(x => x.Id == first).Name);
        Assert.NotNull(second);
    }

    [Fact]
    public void RemoveFolder_clears_assignments_of_that_folder()
    {
        ComponentLibrarySettingsStore store = NewStore();
        string? folderId = store.AddFolder("常用");
        Assert.True(store.Assign("component-a", folderId));
        Assert.True(store.Assign("component-b", folderId));

        Assert.True(store.RemoveFolder(folderId!));

        Assert.Empty(store.GetFolders());
        Assert.Null(store.GetAssignedFolderId("component-a"));
        Assert.Null(store.GetAssignedFolderId("component-b"));
    }

    [Fact]
    public void Assign_to_unknown_folder_is_rejected()
    {
        ComponentLibrarySettingsStore store = NewStore();

        Assert.False(store.Assign("component-a", "folder-missing"));
        Assert.Null(store.GetAssignedFolderId("component-a"));
    }

    [Fact]
    public void Assign_null_clears_assignment()
    {
        ComponentLibrarySettingsStore store = NewStore();
        string? folderId = store.AddFolder("常用");
        Assert.True(store.Assign("component-a", folderId));

        Assert.True(store.Assign("component-a", null));
        Assert.Null(store.GetAssignedFolderId("component-a"));
    }

    [Fact]
    public void Changed_event_fires_on_mutation()
    {
        ComponentLibrarySettingsStore store = NewStore();
        int fired = 0;
        store.Changed += (_, _) => fired++;

        string? folderId = store.AddFolder("常用");
        store.Assign("component-a", folderId);
        store.RenameFolder(folderId!, "改名");
        store.RemoveFolder(folderId!);

        Assert.Equal(4, fired);
    }

    [Fact]
    public void Corrupt_file_falls_back_to_empty_and_backs_up()
    {
        File.WriteAllText(FilePath, "{ this is not json");

        ComponentLibrarySettingsStore store = NewStore();

        Assert.Empty(store.GetFolders());
        Assert.NotNull(store.LastError);
        Assert.True(File.Exists(FilePath + ".corrupt"));
    }

    [Fact]
    public void Unknown_assignment_target_is_dropped_on_load()
    {
        File.WriteAllText(
            FilePath,
            """
            {
              "SchemaVersion": 1,
              "Folders": [ { "Id": "f1", "Name": "常用" } ],
              "Assignments": { "component-a": "f1", "component-b": "missing" }
            }
            """);

        ComponentLibrarySettingsStore store = NewStore();

        Assert.Equal("f1", store.GetAssignedFolderId("component-a"));
        Assert.Null(store.GetAssignedFolderId("component-b"));
    }
}
