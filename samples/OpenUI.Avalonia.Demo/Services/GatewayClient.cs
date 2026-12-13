using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace OpenUI.Avalonia.Demo.Services;

public static class GatewayClient
{
    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromMinutes(2)
    };

    private static readonly HttpClient ImageProbeHttp = new()
    {
        Timeout = TimeSpan.FromSeconds(4)
    };

    static GatewayClient()
    {
        ImageProbeHttp.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
        ImageProbeHttp.DefaultRequestHeaders.Accept.ParseAdd("image/jpeg,image/png,image/webp,image/gif,image/*;q=0.8");
    }

    private static readonly object EnvLock = new();
    private static bool _dotEnvLoaded;

    private const string DefaultGatewayUrl = "https://api.thesys.dev/v1/chat/completions";
    private const string DefaultGatewayModel = "google/gemini-4-neon-free";
    private const string DefaultOpenAiUrl = "https://api.openai.com/v1/chat/completions";
    private const string DefaultOpenAiModel = "gpt-4o-mini";

    private const string SystemPrompt = """
        You generate valid OpenUI Lang 1.1 programs ONLY (no markdown fences, no prose).
        Root component must be `root = Stack([...], "column", "m")`.
        Available components and exact positional parameters:
        - Stack(children, direction?, gap?, align?)  // direction: "column"|"row"; gap: "none"|"xs"|"s"|"m"|"l"|"xl"; align: "start"|"center"|"end"|"stretch"
        - Card(children, variant?)  // variant: "card"|"sunk"
        - CardHeader(title, subtitle?)
        - Header(title, subtitle?, level?)
        - Divider()
        - Tabs(items) with TabItem(value, label, children)
        - List(items)
        - Text(text, size?, weight?, tone?)  // size: "xs"|"small"|"body"|"large"; weight: "normal"|"medium"|"semibold"|"bold"; tone: "default"|"muted"|"success"|"warning"|"danger"|"info"
        - Metric(label, value, delta?, trend?)  // trend: "up"|"down"|"neutral"
        - Tag(text, variant?)  // variant: "info"|"success"|"warning"|"danger"
        - Callout(variant, title, description?)  // variant: "info"|"success"|"warning"|"danger"
        - ProgressBar(value, max?, label?)
        - CodeBlock(code, language?)
        - Image(src, alt?, height?)
        - Table(columns, rows) with Col(label, key?)
        - Button(label, action?, variant?)  // action: null or Action([@ToAssistant("...")]) (never a plain string); variant: "primary"|"secondary"|"outline"|"danger"
        - Form(name, children, buttons?)  // buttons: a single Stack([btn1, btn2], "row") component (never a raw array)
        - FormControl(label, children, hint?)
        - Input(name, placeholder?, type?, rules?, value?, label?)
        - Select(name, options, placeholder?, rules?, value?, label?) with SelectItem(value, label)
        - Checkbox(name, label, checked?)
        - Toggle(name, label, checked?)
        - Series(category, values)
        - BarChart(labels, series, title?)
        - LineChart(labels, series, title?)
        - AreaChart(labels, series, title?)
        - PieChart(labels, values, title?)
        Write `root` first, then define referenced statements below.
        When the user asks for photos, pictures, or visual galleries, call the search_images tool first and use the returned image_url (or thumbnail_url) inside Image(src, alt, height) components. Prefer JPEG/PNG image URLs. Never draw ASCII art for photos.
        """;

    private static void EnsureDotEnvLoaded()
    {
        if (_dotEnvLoaded) return;
        lock (EnvLock)
        {
            if (_dotEnvLoaded) return;

            var candidateDirs = new List<string>();
            AddAncestors(candidateDirs, Directory.GetCurrentDirectory(), 5);
            AddAncestors(candidateDirs, AppContext.BaseDirectory, 5);

            foreach (var dir in candidateDirs)
            {
                LoadEnvFileIfExists(Path.Combine(dir, ".env.local"));
                LoadEnvFileIfExists(Path.Combine(dir, ".env"));
            }

            _dotEnvLoaded = true;
        }
    }

    private static void AddAncestors(List<string> dirs, string? startPath, int maxDepth)
    {
        if (string.IsNullOrWhiteSpace(startPath)) return;
        var current = new DirectoryInfo(startPath);
        for (var i = 0; i <= maxDepth && current != null; i++)
        {
            if (!dirs.Contains(current.FullName, StringComparer.OrdinalIgnoreCase))
            {
                dirs.Add(current.FullName);
            }
            current = current.Parent;
        }
    }

    private static void LoadEnvFileIfExists(string filePath)
    {
        if (!File.Exists(filePath)) return;

        foreach (var rawLine in File.ReadAllLines(filePath))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;

            if (line.StartsWith("export ", StringComparison.Ordinal))
            {
                line = line.Substring(7).TrimStart();
            }

            var eq = line.IndexOf('=');
            if (eq <= 0) continue;

            var key = line.Substring(0, eq).Trim();
            if (key.Length == 0) continue;

            var val = line.Substring(eq + 1).Trim();
            if (val.Length >= 2 &&
                ((val.StartsWith('"') && val.EndsWith('"')) || (val.StartsWith('\'') && val.EndsWith('\''))))
            {
                val = val.Substring(1, val.Length - 2);
            }

            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(key)) && !string.IsNullOrEmpty(val))
            {
                Environment.SetEnvironmentVariable(key, val);
            }
        }
    }

    public static bool IsConfigured(out string providerLabel)
    {
        EnsureDotEnvLoaded();

        var thesys = Environment.GetEnvironmentVariable("THESYS_API_KEY");
        if (!string.IsNullOrWhiteSpace(thesys))
        {
            var model = Environment.GetEnvironmentVariable("OPENUI_MODEL");
            if (string.IsNullOrWhiteSpace(model)) model = DefaultGatewayModel;
            providerLabel = $"OpenUI Gateway ready (model: {model})";
            return true;
        }

        var openai = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        if (!string.IsNullOrWhiteSpace(openai))
        {
            var model = Environment.GetEnvironmentVariable("OPENUI_MODEL");
            if (string.IsNullOrWhiteSpace(model)) model = DefaultOpenAiModel;
            providerLabel = $"OpenAI-Compatible SSE ready (model: {model})";
            return true;
        }

        providerLabel = "No API key found (add THESYS_API_KEY to .env.local or environment)";
        return false;
    }

    private const string SearchImagesUrl = "https://api.thesys.dev/v1/search/images";

    private sealed class ToolCallAccumulator
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public StringBuilder Arguments { get; } = new();
    }

    public static Task StreamAsync(
        string userPrompt,
        Action<string> onChunk,
        CancellationToken ct = default,
        Action<string>? onStatus = null)
        => StreamInternalAsync(userPrompt, onChunk, allowTools: true, ct, onStatus);

    public static Task FixErrorsAsync(
        string brokenSource,
        IReadOnlyList<string> errorLines,
        Action<string> onChunk,
        CancellationToken ct = default,
        Action<string>? onStatus = null)
    {
        var repairPrompt = $"""
            The following OpenUI Lang 1.1 program has validation/runtime errors.
            Fix ONLY the reported errors while preserving all existing content, layout, data, and Image(...) URLs.
            Return ONLY the complete, valid OpenUI Lang 1.1 program (no markdown fences, no prose).

            Errors:
            {string.Join(Environment.NewLine, errorLines)}

            Current OpenUI Lang program:
            {brokenSource}
            """;

        onStatus?.Invoke($"Repairing {errorLines.Count} error(s)...");
        return StreamInternalAsync(repairPrompt, onChunk, allowTools: false, ct, onStatus);
    }

    private static async Task StreamInternalAsync(
        string userPrompt,
        Action<string> onChunk,
        bool allowTools,
        CancellationToken ct,
        Action<string>? onStatus)
    {
        EnsureDotEnvLoaded();

        var thesysKey = Environment.GetEnvironmentVariable("THESYS_API_KEY");
        var openaiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        var isThesys = !string.IsNullOrWhiteSpace(thesysKey);
        var apiKey = isThesys ? thesysKey : openaiKey;

        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("Set THESYS_API_KEY in .env.local (or environment) to stream via OpenUI Gateway.");

        var url = Environment.GetEnvironmentVariable("OPENUI_GATEWAY_URL");
        if (string.IsNullOrWhiteSpace(url))
            url = isThesys ? DefaultGatewayUrl : DefaultOpenAiUrl;

        var model = Environment.GetEnvironmentVariable("OPENUI_MODEL");
        if (string.IsNullOrWhiteSpace(model))
            model = isThesys ? DefaultGatewayModel : DefaultOpenAiModel;

        var messages = new List<object>
        {
            new { role = "system", content = SystemPrompt },
            new { role = "user", content = userPrompt }
        };

        var tools = isThesys && allowTools
            ? new object[]
            {
                new
                {
                    type = "function",
                    function = new
                    {
                        name = "search_images",
                        description = "Search the web for real photo URLs to display inside Image(src, alt, height) components.",
                        parameters = new
                        {
                            type = "object",
                            properties = new
                            {
                                query = new { type = "string", description = "Descriptive image search query" },
                                num_results = new { type = "integer", description = "Number of images to return (1-8)" }
                            },
                            required = new[] { "query" }
                        }
                    }
                }
            }
            : null;

        for (var round = 0; round < 3; round++)
        {
            var payload = new Dictionary<string, object?>
            {
                ["model"] = model,
                ["stream"] = true,
                ["messages"] = messages
            };
            if (tools != null)
            {
                payload["tools"] = tools;
            }

            using var req = new HttpRequestMessage(HttpMethod.Post, url);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

            using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                var errBody = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                var errMsg = TryExtractErrorMessage(errBody) ?? $"HTTP {(int)resp.StatusCode} {resp.ReasonPhrase}";
                throw new InvalidOperationException(errMsg);
            }

            await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var reader = new StreamReader(stream);

            var assistantText = new StringBuilder();
            var toolCalls = new SortedDictionary<int, ToolCallAccumulator>();

            string? line;
            while (!ct.IsCancellationRequested && (line = await reader.ReadLineAsync(ct).ConfigureAwait(false)) != null)
            {
                if (string.IsNullOrWhiteSpace(line) || !line.StartsWith("data:", StringComparison.Ordinal))
                    continue;

                var data = line.Substring(5).Trim();
                if (data == "[DONE]") break;

                string? streamErrorMessage = null;
                try
                {
                    using var doc = JsonDocument.Parse(data);
                    if (doc.RootElement.TryGetProperty("error", out var errElem))
                    {
                        if (errElem.TryGetProperty("message", out var msgElem) && msgElem.ValueKind == JsonValueKind.String)
                            streamErrorMessage = msgElem.GetString();
                        else
                            streamErrorMessage = errElem.GetRawText();
                    }
                    else if (doc.RootElement.TryGetProperty("choices", out var choices)
                        && choices.GetArrayLength() > 0)
                    {
                        var choice = choices[0];
                        if (choice.TryGetProperty("delta", out var delta))
                        {
                            if (delta.TryGetProperty("content", out var content)
                                && content.ValueKind == JsonValueKind.String)
                            {
                                var text = content.GetString();
                                if (!string.IsNullOrEmpty(text))
                                {
                                    assistantText.Append(text);
                                    onChunk(text);
                                }
                            }

                            if (delta.TryGetProperty("tool_calls", out var tcArr)
                                && tcArr.ValueKind == JsonValueKind.Array)
                            {
                                foreach (var tc in tcArr.EnumerateArray())
                                {
                                    var idx = tc.TryGetProperty("index", out var idxEl) && idxEl.TryGetInt32(out var i) ? i : 0;
                                    if (!toolCalls.TryGetValue(idx, out var acc))
                                    {
                                        acc = new ToolCallAccumulator();
                                        toolCalls[idx] = acc;
                                    }

                                    if (tc.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String)
                                    {
                                        acc.Id = idEl.GetString() ?? acc.Id;
                                    }

                                    if (tc.TryGetProperty("function", out var fnEl))
                                    {
                                        if (fnEl.TryGetProperty("name", out var nameEl) && nameEl.ValueKind == JsonValueKind.String)
                                            acc.Name += nameEl.GetString();
                                        if (fnEl.TryGetProperty("arguments", out var argsEl) && argsEl.ValueKind == JsonValueKind.String)
                                            acc.Arguments.Append(argsEl.GetString());
                                    }
                                }
                            }
                        }
                    }
                }
                catch (JsonException)
                {
                    // Ignore partial/malformed SSE keepalive frames
                }

                if (!string.IsNullOrWhiteSpace(streamErrorMessage))
                {
                    throw new InvalidOperationException(streamErrorMessage);
                }
            }

            if (toolCalls.Count == 0)
            {
                break;
            }

            var assistantToolCallsPayload = toolCalls.Values.Select(tc => new
            {
                id = string.IsNullOrWhiteSpace(tc.Id) ? $"call_{Guid.NewGuid():N}" : tc.Id,
                type = "function",
                function = new
                {
                    name = tc.Name,
                    arguments = tc.Arguments.ToString()
                }
            }).ToArray();

            messages.Add(new
            {
                role = "assistant",
                content = assistantText.Length > 0 ? assistantText.ToString() : null,
                tool_calls = assistantToolCallsPayload
            });

            for (var ti = 0; ti < assistantToolCallsPayload.Length; ti++)
            {
                var tc = assistantToolCallsPayload[ti];
                string resultJson;
                if (tc.function.name == "search_images")
                {
                    resultJson = await ExecuteImageSearchAsync(thesysKey!, tc.function.arguments, onStatus, ct).ConfigureAwait(false);
                }
                else
                {
                    resultJson = JsonSerializer.Serialize(new { error = $"Unknown tool: {tc.function.name}" });
                }

                messages.Add(new
                {
                    role = "tool",
                    tool_call_id = tc.id,
                    content = resultJson
                });
            }

            onStatus?.Invoke("Generating UI with images...");
        }
    }

    private static async Task<string> ExecuteImageSearchAsync(
        string thesysKey,
        string argumentsJson,
        Action<string>? onStatus,
        CancellationToken ct)
    {
        var query = string.Empty;
        var numResults = 5;

        try
        {
            using var argsDoc = JsonDocument.Parse(argumentsJson);
            if (argsDoc.RootElement.TryGetProperty("query", out var qEl) && qEl.ValueKind == JsonValueKind.String)
                query = qEl.GetString() ?? string.Empty;
            if (argsDoc.RootElement.TryGetProperty("num_results", out var nEl) && nEl.TryGetInt32(out var n))
                numResults = Math.Clamp(n, 1, 8);
        }
        catch (JsonException)
        {
        }

        if (string.IsNullOrWhiteSpace(query))
        {
            return JsonSerializer.Serialize(new { error = "Missing query" });
        }

        onStatus?.Invoke($"Searching images: \"{query}\"...");

        using var req = new HttpRequestMessage(HttpMethod.Post, SearchImagesUrl);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", thesysKey);
        req.Content = new StringContent(
            JsonSerializer.Serialize(new { query, num_results = numResults }),
            Encoding.UTF8,
            "application/json");

        using var resp = await Http.SendAsync(req, ct).ConfigureAwait(false);
        var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
        {
            var errMsg = TryExtractErrorMessage(body) ?? $"HTTP {(int)resp.StatusCode}";
            return JsonSerializer.Serialize(new { error = errMsg });
        }

        try
        {
            using var doc = JsonDocument.Parse(body);
            var rawItems = new List<(string? Title, string? ImageUrl, string? ThumbnailUrl, string? Source)>();
            if (doc.RootElement.TryGetProperty("results", out var results) && results.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in results.EnumerateArray())
                {
                    rawItems.Add((
                        item.TryGetProperty("title", out var t) ? t.GetString() : null,
                        item.TryGetProperty("image_url", out var u) ? u.GetString() : null,
                        item.TryGetProperty("thumbnail_url", out var th) ? th.GetString() : null,
                        item.TryGetProperty("source", out var s) ? s.GetString() : null
                    ));
                }
            }

            var probeTasks = rawItems.Select(async item =>
            {
                var verified = await PickReachableImageUrlAsync(item.ImageUrl, item.ThumbnailUrl, ct).ConfigureAwait(false);
                return (item.Title, VerifiedUrl: verified, FallbackUrl: item.ThumbnailUrl ?? item.ImageUrl, item.Source);
            });

            var probed = await Task.WhenAll(probeTasks).ConfigureAwait(false);
            var verifiedList = probed
                .Where(p => !string.IsNullOrWhiteSpace(p.VerifiedUrl))
                .Select(p => new
                {
                    title = p.Title,
                    image_url = p.VerifiedUrl,
                    source = p.Source
                })
                .ToList();

            if (verifiedList.Count > 0)
            {
                return JsonSerializer.Serialize(verifiedList);
            }

            var fallbackList = probed
                .Where(p => !string.IsNullOrWhiteSpace(p.FallbackUrl))
                .Select(p => new
                {
                    title = p.Title,
                    image_url = p.FallbackUrl,
                    source = p.Source
                })
                .ToList();

            return JsonSerializer.Serialize(fallbackList);
        }
        catch (JsonException)
        {
            return body;
        }
    }

    private static async Task<string?> PickReachableImageUrlAsync(string? imageUrl, string? thumbnailUrl, CancellationToken ct)
    {
        if (await IsReachableImageUrlAsync(imageUrl, ct).ConfigureAwait(false))
            return imageUrl;
        if (await IsReachableImageUrlAsync(thumbnailUrl, ct).ConfigureAwait(false))
            return thumbnailUrl;
        return null;
    }

    private static async Task<bool> IsReachableImageUrlAsync(string? url, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(url) ||
            !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return false;
        }

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, uri);
            using var resp = await ImageProbeHttp.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return false;

            var mediaType = resp.Content.Headers.ContentType?.MediaType;
            if (string.IsNullOrWhiteSpace(mediaType)) return true;

            if (mediaType.Equals("image/svg+xml", StringComparison.OrdinalIgnoreCase) ||
                mediaType.Equals("image/avif", StringComparison.OrdinalIgnoreCase) ||
                !mediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string? TryExtractErrorMessage(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var err)
                && err.TryGetProperty("message", out var msg)
                && msg.ValueKind == JsonValueKind.String)
            {
                return msg.GetString();
            }
        }
        catch (JsonException)
        {
        }
        return body.Length > 240 ? body.Substring(0, 240) + "..." : body;
    }
}
