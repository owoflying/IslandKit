using System.Text.Json;
using ClassIslandPlus.Core.Marketplace;
using Xunit;

namespace ClassIslandPlus.Core.Tests;

public class MarketplacePayloadParserTests
{
    private const string SiteRoot = "https://ccipx.minisvc.com";

    private static string MakePluginJson(string id = "demo.plugin", string? chunkPath = null) =>
        $$"""
        [
          {
            "DownloadUrl": "https://github.com/demo/repo/releases/download/1.0.0/demo.cipx",
            "DownloadMd5": "E4DDF56FE911D6CD95339DE770539AC9",
            "Manifest": {
              "EntranceAssembly": "demo.dll",
              "Name": "Demo Plugin",
              "Id": "{{id}}",
              "Description": "A demo plugin",
              "Icon": "icon.png",
              "Readme": "https://github.com/demo/repo/raw/master/README.md",
              "Url": "https://github.com/demo/repo",
              "Version": "1.0.0",
              "ApiVersion": "2.0.0.0",
              "Author": "demo",
              "Dependencies": [
                { "Id": "ink.lipoly.ext.lychee", "IsRequired": true },
                { "Id": "optional.lib", "IsRequired": false }
              ]
            },
            "RealIconPath": "https://github.com/demo.png",
            "DownloadCount": 1234,
            "StarsCount": 56,
            "IsActive": false,
            "LocalDownloadChunkManifest": "{{chunkPath ?? $"/cipx-chunks/latest__{id}/manifest.json"}}",
            "LocalReadmeUrl": "/readmes/demo.md",
            "CachedIconFile": "demo.png",
            "CachedIconFileMin": "demo.min.webp"
          }
        ]
        """;

    private static string MakeHtml(string payload)
    {
        string escaped = JsonSerializer.Serialize(payload);
        return $"<html><script>self.__next_f.push([1,{escaped}])</script></html>";
    }

    [Fact]
    public void ExtractNextFPayload_handles_multiple_pushes_and_escapes()
    {
        string escaped1 = JsonSerializer.Serialize("1b:[\"$\",\"$L23\",null,{\"plugins\":[");
        string escaped2 = JsonSerializer.Serialize("[{\"Manifest\":{\"Id\":\"a\"}}]");
        string escaped3 = JsonSerializer.Serialize("]}]\n");
        string html = "<html>" +
                      $"self.__next_f.push([1,{escaped1}])</script>" +
                      $"<script>self.__next_f.push([1,{escaped2}])</script>" +
                      $"<script>self.__next_f.push([1,{escaped3}])</script></html>";

        string payload = MarketplacePayloadParser.ExtractNextFPayload(html);

        Assert.Contains("\"plugins\":", payload);
        Assert.Contains("\"Id\":\"a\"", payload);
        Assert.Contains("]}]", payload);
    }

    [Fact]
    public void ExtractNextFPayload_returns_empty_without_marker()
    {
        Assert.Equal("", MarketplacePayloadParser.ExtractNextFPayload("<html>hello</html>"));
        Assert.Equal("", MarketplacePayloadParser.ExtractNextFPayload(""));
    }

    [Fact]
    public void ParsePlugins_reads_all_fields_from_rsc_payload()
    {
        string array = MakePluginJson();
        string payload = "1b:[\"$\",\"$L23\",null,{\"plugins\":" + array + "}]\n";
        string html = MakeHtml(payload);

        IReadOnlyList<MarketplacePlugin> plugins = MarketplacePayloadParser.ParsePlugins(
            MarketplacePayloadParser.ExtractNextFPayload(html));

        MarketplacePlugin plugin = Assert.Single(plugins);
        Assert.Equal("demo.plugin", plugin.Id);
        Assert.Equal("Demo Plugin", plugin.Name);
        Assert.Equal("A demo plugin", plugin.Description);
        Assert.Equal("1.0.0", plugin.Version);
        Assert.Equal("2.0.0.0", plugin.ApiVersion);
        Assert.Equal("demo", plugin.Author);
        Assert.Equal("https://github.com/demo/repo", plugin.ProjectUrl);
        Assert.Equal("https://github.com/demo/repo/raw/master/README.md", plugin.ReadmeUrl);
        Assert.Equal("https://github.com/demo.png", plugin.IconUrl);
        Assert.Equal("https://github.com/demo/repo/releases/download/1.0.0/demo.cipx", plugin.DownloadUrl);
        Assert.Equal("E4DDF56FE911D6CD95339DE770539AC9", plugin.DownloadMd5);
        Assert.Equal("/cipx-chunks/latest__demo.plugin/manifest.json", plugin.ChunkManifestPath);
        Assert.Equal("/readmes/demo.md", plugin.LocalReadmePath);
        Assert.Equal(1234, plugin.DownloadCount);
        Assert.Equal(56, plugin.StarsCount);
        Assert.Contains("ink.lipoly.ext.lychee", plugin.DependenciesJson);
        Assert.Contains("\"IsRequired\":true", plugin.DependenciesJson);
        Assert.Contains("optional.lib", plugin.DependenciesJson);
        Assert.Contains("\"IsRequired\":false", plugin.DependenciesJson);
        Assert.Equal("demo.png", plugin.CachedIconFile);
        Assert.Equal("demo.min.webp", plugin.CachedIconFileMin);
    }

    [Fact]
    public void ParsePlugins_ignores_entries_without_manifest_id()
    {
        string payload = "{\"plugins\":[{\"Manifest\":{\"Name\":\"no id\"}},{\"Manifest\":{\"Id\":\"\"}}]}";

        Assert.Empty(MarketplacePayloadParser.ParsePlugins(payload));
    }

    [Fact]
    public void ParsePlugins_returns_empty_for_invalid_or_missing_payload()
    {
        Assert.Empty(MarketplacePayloadParser.ParsePlugins(""));
        Assert.Empty(MarketplacePayloadParser.ParsePlugins("nothing here"));
        Assert.Empty(MarketplacePayloadParser.ParsePlugins("{\"plugins\":[broken"));
    }

    [Fact]
    public void ParseChunkManifest_reads_chunks_and_checksums()
    {
        string json = """
            {
              "fileName": "demo.cipx",
              "totalSize": 3210211,
              "chunkSize": 196608,
              "chunks": ["/cipx-chunks/latest__demo/a.part", "/cipx-chunks/latest__demo/b.part"],
              "chunkMd5s": ["aaa", "bbb"],
              "md5": "E4DDF56FE911D6CD95339DE770539AC9"
            }
            """;

        MarketplaceChunkManifest? manifest = MarketplacePayloadParser.ParseChunkManifest(json);

        Assert.NotNull(manifest);
        Assert.Equal("demo.cipx", manifest.FileName);
        Assert.Equal(3210211, manifest.TotalSize);
        Assert.Equal(196608, manifest.ChunkSize);
        Assert.Equal(["/cipx-chunks/latest__demo/a.part", "/cipx-chunks/latest__demo/b.part"], manifest.Chunks);
        Assert.Equal(["aaa", "bbb"], manifest.ChunkMd5s);
        Assert.Equal("E4DDF56FE911D6CD95339DE770539AC9", manifest.Md5);
    }

    [Fact]
    public void ParseChunkManifest_rejects_invalid_manifest()
    {
        Assert.Null(MarketplacePayloadParser.ParseChunkManifest(""));
        Assert.Null(MarketplacePayloadParser.ParseChunkManifest("not json"));
        Assert.Null(MarketplacePayloadParser.ParseChunkManifest("{\"chunks\":[]}"));
        Assert.Null(MarketplacePayloadParser.ParseChunkManifest("{\"fileName\":\"x\"}"));
    }

    [Fact]
    public void ResolveChunkUrls_resolves_root_relative_paths()
    {
        IReadOnlyList<string> urls = MarketplacePayloadParser.ResolveChunkUrls(
            SiteRoot,
            "/cipx-chunks/latest__demo/manifest.json",
            ["/cipx-chunks/latest__demo/a.part", "/cipx-chunks/latest__demo/b.part"]);

        Assert.Equal(
            ["https://ccipx.minisvc.com/cipx-chunks/latest__demo/a.part",
             "https://ccipx.minisvc.com/cipx-chunks/latest__demo/b.part"],
            urls);
    }

    [Fact]
    public void ResolveChunkUrls_resolves_manifest_relative_and_absolute_paths()
    {
        IReadOnlyList<string> urls = MarketplacePayloadParser.ResolveChunkUrls(
            SiteRoot,
            "https://ccipx.minisvc.com/cipx-chunks/latest__demo/manifest.json",
            ["a.part", "https://cdn.example.com/b.part"]);

        Assert.Equal(
            ["https://ccipx.minisvc.com/cipx-chunks/latest__demo/a.part",
             "https://cdn.example.com/b.part"],
            urls);
    }
}
