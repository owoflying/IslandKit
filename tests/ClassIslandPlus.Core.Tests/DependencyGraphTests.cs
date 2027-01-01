using ClassIslandPlus.Core.Dependencies;
using Xunit;

namespace ClassIslandPlus.Core.Tests;

public class DependencyGraphTests
{
    private static DependencyEdge E(string to, bool required = true) => new("root", to, required);

    private static DependencyCatalog Catalog(params DependencyCatalogEntry[] entries) => new(entries);

    private static DependencyCatalogEntry P(string id, params DependencyEdge[] deps) =>
        new(id, "Name-" + id, "1.0.0", deps);

    [Fact]
    public void Build_returns_empty_for_missing_root_or_catalog()
    {
        Assert.Empty(DependencyGraph.Build(Catalog(), "root"));
        Assert.Empty(DependencyGraph.Build(Catalog(P("root")), ""));
    }

    [Fact]
    public void Required_dependency_selected_by_default_optional_not()
    {
        DependencyCatalog catalog = Catalog(
            P("root", E("required.one"), new DependencyEdge("root", "optional.one", false)),
            P("required.one"),
            P("optional.one"));

        IReadOnlyList<DependencySelectionItem> items = DependencyGraph.Build(catalog, "root");

        Assert.Equal(2, items.Count);
        DependencySelectionItem req = Assert.Single(items, x => x.Id == "required.one");
        DependencySelectionItem opt = Assert.Single(items, x => x.Id == "optional.one");
        Assert.True(req.IsRequired);
        Assert.True(req.IsSelectedByDefault);
        Assert.False(opt.IsRequired);
        Assert.False(opt.IsSelectedByDefault);
    }

    [Fact]
    public void Installed_and_queued_dependencies_are_not_selected_or_expanded()
    {
        DependencyCatalog catalog = Catalog(
            P("root", E("installed"), E("queued"), E("normal")),
            P("installed", E("nested.of.installed")),
            P("queued", E("nested.of.queued")),
            P("normal", E("nested.of.normal")),
            P("nested.of.installed"),
            P("nested.of.queued"),
            P("nested.of.normal"));
        catalog.InstalledIds.Add("installed");
        catalog.QueuedIds.Add("queued");

        IReadOnlyList<DependencySelectionItem> items = DependencyGraph.Build(catalog, "root");

        Assert.DoesNotContain(items, x => x.Id == "nested.of.installed");
        Assert.DoesNotContain(items, x => x.Id == "nested.of.queued");
        Assert.Contains(items, x => x.Id == "nested.of.normal");
        DependencySelectionItem installed = items.Single(x => x.Id == "installed");
        DependencySelectionItem queued = items.Single(x => x.Id == "queued");
        Assert.True(installed.IsInstalled);
        Assert.False(installed.IsSelectedByDefault);
        Assert.False(queued.IsSelectedByDefault);
    }

    [Fact]
    public void Nested_dependencies_are_expanded_with_depth()
    {
        DependencyCatalog catalog = Catalog(
            P("root", E("a")),
            P("a", new DependencyEdge("a", "b", true)),
            P("b", new DependencyEdge("b", "c", false)),
            P("c"));

        IReadOnlyList<DependencySelectionItem> items = DependencyGraph.Build(catalog, "root");

        Assert.Equal(3, items.Count);
        Assert.Equal(1, items.Single(x => x.Id == "a").Depth);
        Assert.Equal(2, items.Single(x => x.Id == "b").Depth);
        Assert.Equal(3, items.Single(x => x.Id == "c").Depth);
        Assert.False(items.Single(x => x.Id == "c").IsRequired);
    }

    [Fact]
    public void Circular_dependencies_do_not_loop()
    {
        DependencyCatalog catalog = Catalog(
            P("root", E("a")),
            P("a", new DependencyEdge("a", "b", true)),
            P("b", new DependencyEdge("b", "a", true)));

        IReadOnlyList<DependencySelectionItem> items = DependencyGraph.Build(catalog, "root");

        Assert.Equal(2, items.Count);
    }

    [Fact]
    public void Shared_dependency_becomes_required_and_keeps_min_depth()
    {
        DependencyCatalog catalog = Catalog(
            P("root", new DependencyEdge("root", "opt", false), E("req")),
            P("opt", new DependencyEdge("opt", "shared", true)),
            P("req", new DependencyEdge("req", "shared", false)),
            P("shared"));

        IReadOnlyList<DependencySelectionItem> items = DependencyGraph.Build(catalog, "root");
        DependencySelectionItem shared = items.Single(x => x.Id == "shared");

        Assert.True(shared.IsRequired);
        Assert.True(shared.IsSelectedByDefault);
        Assert.Equal(2, shared.Depth);
    }

    [Fact]
    public void Unresolvable_required_dependency_is_marked_with_warning()
    {
        DependencyCatalog catalog = Catalog(P("root", E("missing")));

        IReadOnlyList<DependencySelectionItem> items = DependencyGraph.Build(catalog, "root");
        DependencySelectionItem missing = Assert.Single(items);

        Assert.False(missing.IsResolvable);
        Assert.False(missing.IsSelectedByDefault);
        // 市场里找不到的必选依赖只做提示，不归为"用户取消勾选"的警告。
    }

    [Fact]
    public void ResolveDownloadOrder_puts_dependencies_before_root_and_skips_unselected()
    {
        DependencyCatalog catalog = Catalog(
            P("root", E("a"), new DependencyEdge("root", "opt", false)),
            P("a", new DependencyEdge("a", "b", true)),
            P("b"),
            P("opt"));
        IReadOnlyList<DependencySelectionItem> items = DependencyGraph.Build(catalog, "root");
        HashSet<string> selected = ["a", "b"];

        IReadOnlyList<string> order = DependencyGraph.ResolveDownloadOrder(items, selected, "root");

        Assert.Equal(["b", "a", "root"], order);
    }

    [Fact]
    public void ResolveDownloadOrder_excludes_installed_and_unresolvable()
    {
        DependencyCatalog catalog = Catalog(
            P("root", E("installed"), E("missing")),
            P("installed"));
        catalog.InstalledIds.Add("installed");
        IReadOnlyList<DependencySelectionItem> items = DependencyGraph.Build(catalog, "root");
        HashSet<string> selected = ["installed", "missing"];

        IReadOnlyList<string> order = DependencyGraph.ResolveDownloadOrder(items, selected, "root");

        Assert.Equal(["root"], order);
    }

    [Fact]
    public void ShouldWarnAboutRequiredMissing_detects_unchecked_required_only()
    {
        DependencyCatalog catalog = Catalog(
            P("root", E("req"), new DependencyEdge("root", "opt", false)),
            P("req"), P("opt"));
        IReadOnlyList<DependencySelectionItem> items = DependencyGraph.Build(catalog, "root");

        Assert.True(DependencyGraph.ShouldWarnAboutRequiredMissing(items, new HashSet<string> { "opt" }));
        Assert.False(DependencyGraph.ShouldWarnAboutRequiredMissing(items, new HashSet<string> { "req" }));
    }

    [Fact]
    public void FailedDependencies_excludes_root()
    {
        DependencyCatalog catalog = Catalog(P("root", E("dep")), P("dep"));
        IReadOnlyList<DependencySelectionItem> items = DependencyGraph.Build(catalog, "root");

        Assert.Equal(["dep"], DependencyGraph.FailedDependencies(items, new HashSet<string> { "dep", "root" }, "root"));
    }
}
