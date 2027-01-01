using ClassIslandPlus.Core.Components;
using Xunit;

namespace ClassIslandPlus.Core.Tests;

public class ComponentSourceResolverTests
{
    private static readonly PluginSourceDescriptor[] Plugins =
    [
        new("extraisland", "ExtraIsland", @"C:\App\data\Plugins\extraisland", "ExtraIsland.dll"),
        new("classislandplus", "ClassIsland+", @"C:\App\data\Plugins\classislandplus", "ClassIslandPlus.dll")
    ];

    [Fact]
    public void Assembly_inside_plugin_folder_maps_to_plugin()
    {
        (string id, string name) = ComponentSourceResolver.Resolve(
            @"C:\App\data\Plugins\extraisland\ExtraIsland.dll",
            "ExtraIsland",
            Plugins);

        Assert.Equal("extraisland", id);
        Assert.Equal("ExtraIsland", name);
    }

    [Fact]
    public void Assembly_in_subfolder_still_maps_to_plugin()
    {
        (string id, string name) = ComponentSourceResolver.Resolve(
            @"C:\App\data\Plugins\classislandplus\libs\Nested.dll",
            "Nested",
            Plugins);

        Assert.Equal("classislandplus", id);
        Assert.Equal("ClassIsland+", name);
    }

    [Fact]
    public void Built_in_assembly_maps_to_builtin_source()
    {
        (string id, string name) = ComponentSourceResolver.Resolve(
            @"C:\App\app\ClassIsland.dll",
            "ClassIsland",
            Plugins);

        Assert.Equal(ComponentLibraryOrganizer.BuiltInSourceId, id);
        Assert.Equal(ComponentLibraryOrganizer.BuiltInSourceName, name);
    }

    [Fact]
    public void Unknown_assembly_falls_back_to_unknown()
    {
        (string id, string name) = ComponentSourceResolver.Resolve(
            @"C:\Temp\Other.dll",
            "Other",
            Plugins);

        Assert.Equal("unknown", id);
        Assert.Equal(ComponentLibraryOrganizer.UnknownSourceName, name);
    }

    [Fact]
    public void Entry_preserves_component_metadata()
    {
        ComponentEntry entry = ComponentSourceResolver.CreateEntry(
            "id-1",
            "时钟",
            "显示时间",
            @"C:\App\data\Plugins\extraisland\ExtraIsland.dll",
            "ExtraIsland",
            Plugins);

        Assert.Equal("id-1", entry.Id);
        Assert.Equal("时钟", entry.Name);
        Assert.Equal("显示时间", entry.Description);
        Assert.Equal("extraisland", entry.SourceId);
        Assert.Equal("ExtraIsland", entry.SourceName);
    }
}
