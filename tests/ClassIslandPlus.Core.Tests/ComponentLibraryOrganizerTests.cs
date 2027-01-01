using ClassIslandPlus.Core.Components;
using Xunit;

namespace ClassIslandPlus.Core.Tests;

public class ComponentLibraryOrganizerTests
{
    private static ComponentEntry Entry(string id, string name, string sourceId, string sourceName, string description = "")
    {
        return new ComponentEntry(id, name, description, sourceId, sourceName);
    }

    private static readonly ComponentEntry[] Entries =
    [
        Entry("builtin-clock", "时钟", "classisland.builtin", "ClassIsland 内置"),
        Entry("builtin-date", "日期", "classisland.builtin", "ClassIsland 内置"),
        Entry("extra-weather", "天气", "extraisland", "ExtraIsland"),
        Entry("extra-duty", "值日表", "extraisland", "ExtraIsland"),
        Entry("fancy-card", "卡片", "FancyAnima", "FancyAnima")
    ];

    [Fact]
    public void Groups_by_source_with_builtin_first()
    {
        IReadOnlyList<ComponentGroup> groups = ComponentLibraryOrganizer.BuildGroups(
            Entries,
            [],
            new Dictionary<string, string>(),
            "",
            null);

        Assert.Equal(
            ["ClassIsland 内置", "ExtraIsland", "FancyAnima"],
            groups.Select(x => x.Name));
        Assert.Equal(2, groups[0].Items.Count);
        Assert.All(groups, g => Assert.False(g.IsCustom));
    }

    [Fact]
    public void Custom_folders_come_first_and_take_assigned_components()
    {
        IReadOnlyList<ComponentFolderDefinition> folders =
        [
            new() { Id = "f1", Name = "常用" }
        ];
        Dictionary<string, string> assignments = new() { ["extra-weather"] = "f1" };

        IReadOnlyList<ComponentGroup> groups = ComponentLibraryOrganizer.BuildGroups(
            Entries,
            folders,
            assignments,
            "",
            null);

        Assert.Equal("常用", groups[0].Name);
        Assert.True(groups[0].IsCustom);
        Assert.Equal(["天气"], groups[0].Items.Select(x => x.Name));

        ComponentGroup? autoExtra = groups.FirstOrDefault(x => x.Key == "auto:extraisland");
        Assert.NotNull(autoExtra);
        Assert.Equal(["值日表"], autoExtra!.Items.Select(x => x.Name));
    }

    [Fact]
    public void Assignment_to_deleted_folder_falls_back_to_auto_group()
    {
        IReadOnlyList<ComponentGroup> groups = ComponentLibraryOrganizer.BuildGroups(
            Entries,
            [],
            new Dictionary<string, string> { ["extra-weather"] = "f-removed" },
            "",
            null);

        ComponentGroup? autoExtra = groups.FirstOrDefault(x => x.Key == "auto:extraisland");
        Assert.NotNull(autoExtra);
        Assert.Equal(["天气", "值日表"], autoExtra!.Items.Select(x => x.Name));
    }

    [Fact]
    public void Search_matches_name_description_id_and_source()
    {
        Assert.Equal(
            ["天气"],
            ComponentLibraryOrganizer.BuildGroups(Entries, [], new Dictionary<string, string>(), "天气", null)
                .SelectMany(x => x.Items)
                .Select(x => x.Name)
                .ToArray());

        Assert.Equal(
            ["卡片"],
            ComponentLibraryOrganizer.BuildGroups(Entries, [], new Dictionary<string, string>(), "FancyAnima", null)
                .SelectMany(x => x.Items)
                .Select(x => x.Name)
                .ToArray());

        Assert.Empty(ComponentLibraryOrganizer.BuildGroups(Entries, [], new Dictionary<string, string>(), "不存在的词", null));
    }

    [Fact]
    public void Source_filter_and_keyword_combine()
    {
        IReadOnlyList<ComponentGroup> groups = ComponentLibraryOrganizer.BuildGroups(
            Entries,
            [],
            new Dictionary<string, string>(),
            "表",
            "extraisland");

        Assert.Single(groups);
        Assert.Equal(["值日表"], groups[0].Items.Select(x => x.Name));
    }

    [Fact]
    public void Empty_groups_are_hidden()
    {
        IReadOnlyList<ComponentGroup> groups = ComponentLibraryOrganizer.BuildGroups(
            Entries,
            [],
            new Dictionary<string, string>(),
            "卡片",
            null);

        Assert.Single(groups);
        Assert.Equal("FancyAnima", groups[0].Name);
    }

    [Fact]
    public void GetSources_orders_builtin_first_and_counts()
    {
        IReadOnlyList<ComponentSource> sources = ComponentLibraryOrganizer.GetSources(Entries);

        Assert.Equal(3, sources.Count);
        Assert.Equal(ComponentLibraryOrganizer.BuiltInSourceId, sources[0].Id);
        Assert.Equal(2, sources[0].Count);
        Assert.Equal(2, sources.First(x => x.Id == "extraisland").Count);
    }

    [Fact]
    public void Unknown_source_name_is_replaced()
    {
        IReadOnlyList<ComponentGroup> groups = ComponentLibraryOrganizer.BuildGroups(
            [Entry("x", "X", "mystery", "")],
            [],
            new Dictionary<string, string>(),
            "",
            null);

        Assert.Equal(ComponentLibraryOrganizer.UnknownSourceName, groups[0].Name);
    }
}
