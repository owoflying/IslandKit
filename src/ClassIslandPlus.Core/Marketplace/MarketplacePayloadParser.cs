using System.Text.Json;

namespace ClassIslandPlus.Core.Marketplace;

/// <summary>
/// 解析 ccipx 网页插件市场的数据：
/// Next.js RSC 载荷里内嵌的插件列表，以及分块下载清单 manifest.json。
/// 只做纯数据处理，不访问网络、不依赖 ClassIsland 运行时。
/// </summary>
public static class MarketplacePayloadParser
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip
    };

    /// <summary>
    /// 从网页 HTML 中提取所有 <c>self.__next_f.push([1,"..."])</c> 的字符串载荷并拼接。
    /// 返回空字符串表示没有找到任何载荷。
    /// </summary>
    public static string ExtractNextFPayload(string html)
    {
        if (string.IsNullOrEmpty(html))
        {
            return "";
        }

        System.Text.StringBuilder builder = new();
        const string marker = "self.__next_f.push([1,";
        int index = 0;
        while (true)
        {
            int start = html.IndexOf(marker, index, StringComparison.Ordinal);
            if (start < 0)
            {
                break;
            }

            int quote = start + marker.Length;
            if (quote >= html.Length || html[quote] != '"')
            {
                index = quote;
                continue;
            }

            // 手工扫描 JSON 字符串字面量，处理转义字符。
            int cursor = quote + 1;
            System.Text.StringBuilder literal = new();
            bool closed = false;
            while (cursor < html.Length)
            {
                char ch = html[cursor++];
                if (ch == '\\' && cursor < html.Length)
                {
                    literal.Append(ch);
                    literal.Append(html[cursor++]);
                    continue;
                }

                if (ch == '"')
                {
                    closed = true;
                    break;
                }

                literal.Append(ch);
            }

            if (closed)
            {
                try
                {
                    builder.Append(JsonSerializer.Deserialize<string>('"' + literal.ToString() + '"'));
                }
                catch (JsonException)
                {
                    // 单个载荷损坏时跳过，不影响其它载荷。
                }
            }

            index = cursor;
        }

        return builder.ToString();
    }

    /// <summary>从 RSC 载荷中解析插件列表。找不到或数据无效时返回空列表。</summary>
    public static IReadOnlyList<MarketplacePlugin> ParsePlugins(string payload)
    {
        if (string.IsNullOrEmpty(payload))
        {
            return [];
        }

        string? arrayJson = FindPluginsArray(payload);
        if (arrayJson == null)
        {
            return [];
        }

        JsonElement root;
        try
        {
            using JsonDocument document = JsonDocument.Parse(arrayJson, new JsonDocumentOptions
            {
                AllowTrailingCommas = true,
                CommentHandling = JsonCommentHandling.Skip
            });
            root = document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return [];
        }

        if (root.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        List<MarketplacePlugin> plugins = [];
        foreach (JsonElement element in root.EnumerateArray())
        {
            MarketplacePlugin? plugin = ParsePlugin(element);
            if (plugin != null)
            {
                plugins.Add(plugin);
            }
        }

        return plugins;
    }

    /// <summary>
    /// 在载荷中定位 <c>"plugins":[...]</c> 数组的原始 JSON 文本（按括号配对，避免受载荷其余部分影响）。
    /// </summary>
    private static string? FindPluginsArray(string payload)
    {
        int marker = payload.IndexOf("\"plugins\":[", StringComparison.Ordinal);
        if (marker < 0)
        {
            return null;
        }

        int start = marker + "\"plugins\":".Length;
        int depth = 0;
        bool inString = false;
        bool escape = false;
        for (int i = start; i < payload.Length; i++)
        {
            char ch = payload[i];
            if (inString)
            {
                if (escape)
                {
                    escape = false;
                }
                else if (ch == '\\')
                {
                    escape = true;
                }
                else if (ch == '"')
                {
                    inString = false;
                }

                continue;
            }

            if (ch == '"')
            {
                inString = true;
            }
            else if (ch == '[')
            {
                depth++;
            }
            else if (ch == ']')
            {
                depth--;
                if (depth == 0)
                {
                    return payload[start..(i + 1)];
                }
            }
        }

        return null;
    }

    private static MarketplacePlugin? ParsePlugin(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        JsonElement manifest = Get(element, "Manifest");
        if (manifest.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        string id = GetString(manifest, "Id");
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        return new MarketplacePlugin(
            id,
            GetString(manifest, "Name"),
            GetString(manifest, "Description"),
            GetString(manifest, "Version"),
            GetString(manifest, "ApiVersion"),
            GetString(manifest, "Author"),
            GetString(manifest, "Url"),
            GetString(manifest, "Readme"),
            GetString(element, "RealIconPath"),
            GetString(element, "DownloadUrl"),
            GetString(element, "DownloadMd5"),
            GetString(element, "LocalDownloadChunkManifest"),
            GetString(element, "LocalReadmeUrl"),
            GetLong(element, "DownloadCount"),
            GetLong(element, "StarsCount"),
            SerializeDependencies(Get(manifest, "Dependencies")),
            GetString(element, "CachedIconFile"),
            GetString(element, "CachedIconFileMin"));
    }

    /// <summary>解析分块下载清单；无效时返回 null。</summary>
    public static MarketplaceChunkManifest? ParseChunkManifest(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                AllowTrailingCommas = true,
                CommentHandling = JsonCommentHandling.Skip
            });
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            List<string> chunks = [];
            JsonElement chunksElement = Get(root, "chunks");
            if (chunksElement.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in chunksElement.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(item.GetString()))
                    {
                        chunks.Add(item.GetString()!);
                    }
                }
            }

            if (chunks.Count == 0)
            {
                return null;
            }

            List<string>? chunkMd5s = null;
            JsonElement md5sElement = Get(root, "chunkMd5s");
            if (md5sElement.ValueKind == JsonValueKind.Array)
            {
                chunkMd5s = [];
                foreach (JsonElement item in md5sElement.EnumerateArray())
                {
                    chunkMd5s.Add(item.ValueKind == JsonValueKind.String ? item.GetString() ?? "" : "");
                }
            }

            return new MarketplaceChunkManifest(
                GetString(root, "fileName"),
                GetLong(root, "totalSize"),
                GetInt(root, "chunkSize"),
                chunks,
                NullableString(Get(root, "md5")),
                chunkMd5s);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// 把清单里的相对分块路径解析为绝对 URL。
    /// </summary>
    /// <param name="siteRoot">网站根地址，例如 https://ccipx.minisvc.com</param>
    /// <param name="manifestPath">清单地址（绝对或相对）。</param>
    /// <param name="chunks">清单中的分块路径列表。</param>
    public static IReadOnlyList<string> ResolveChunkUrls(string siteRoot, string manifestPath, IEnumerable<string> chunks)
    {
        Uri root = new(siteRoot.EndsWith('/') ? siteRoot : siteRoot + "/", UriKind.Absolute);
        Uri baseUri = Uri.TryCreate(manifestPath, UriKind.Absolute, out Uri? absolute)
            ? absolute
            : new Uri(root, manifestPath.StartsWith('/') ? manifestPath.TrimStart('/') : manifestPath);
        Uri manifestDirectory = new(baseUri, ".");

        List<string> urls = [];
        foreach (string chunk in chunks)
        {
            if (string.IsNullOrWhiteSpace(chunk))
            {
                continue;
            }

            // 以 "/" 开头的路径按网站根解析；相对路径按清单所在目录解析。
            Uri resolved = Uri.TryCreate(chunk, UriKind.Absolute, out Uri? absoluteChunk)
                ? absoluteChunk
                : chunk.StartsWith('/')
                    ? new Uri(root, chunk.TrimStart('/'))
                    : new Uri(manifestDirectory, chunk);
            urls.Add(resolved.ToString());
        }

        return urls;
    }

    /// <summary>把依赖列表序列化为 ClassIsland 索引所需的 JSON 数组字符串。</summary>
    private static string SerializeDependencies(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Array)
        {
            return "[]";
        }

        List<object> dependencies = [];
        foreach (JsonElement item in element.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            string id = GetString(item, "Id");
            if (string.IsNullOrWhiteSpace(id))
            {
                continue;
            }

            JsonElement required = Get(item, "IsRequired");
            bool isRequired = required.ValueKind != JsonValueKind.False;
            dependencies.Add(new { Id = id, IsRequired = isRequired });
        }

        return JsonSerializer.Serialize(dependencies);
    }

    private static JsonElement Get(JsonElement element, string name)
    {
        if (element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out JsonElement value))
        {
            return value;
        }

        return default;
    }

    private static string GetString(JsonElement element, string name)
    {
        JsonElement value = Get(element, name);
        return value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";
    }

    private static string? NullableString(JsonElement value)
    {
        return value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    private static long GetLong(JsonElement element, string name)
    {
        JsonElement value = Get(element, name);
        return value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long result) ? result : 0;
    }

    private static int GetInt(JsonElement element, string name)
    {
        JsonElement value = Get(element, name);
        return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int result) ? result : 0;
    }
}
