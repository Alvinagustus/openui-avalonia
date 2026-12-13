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

    private static readonly object EnvLock = new();
    private static bool _dotEnvLoaded;

    private const string DefaultGatewayUrl = "https://api.thesys.dev/v1/chat/completions";
    private const string DefaultGatewayModel = "google/gemini-3.6-flash-free";
    private const string DefaultOpenAiUrl = "https://api.openai.com/v1/chat/completions";
    private const string DefaultOpenAiModel = "gpt-4o-mini";

    private const string SystemPrompt = """
        You generate valid OpenUI Lang 1.1 programs ONLY (no markdown fences, no prose).
        Root component must be `root = Stack([...], "column", "m")`.
        Available components and exact positional parameters:
        - Stack(children, direction?, gap?, align?)
        - Card(children, variant?)
        - CardHeader(title, subtitle?)
        - Header(title, subtitle?, level?)
        - Divider()
        - Tabs(items) with TabItem(value, label, children)
        - List(items)
        - Text(text, size?, weight?, tone?)
        - Metric(label, value, delta?, trend?)
        - Tag(text, variant?)
        - Callout(variant, title, description?)
        - ProgressBar(value, max?, label?)
        - CodeBlock(code, language?)
        - Table(columns, rows) with Col(label, key?)
        - Button(label, action?, variant?)
        - Form(name, children, buttons?)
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

    public static async Task StreamAsync(
        string userPrompt,
        Action<string> onChunk,
        CancellationToken ct = default)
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

        var payload = new
        {
            model,
            stream = true,
            messages = new[]
            {
                new { role = "system", content = SystemPrompt },
                new { role = "user", content = userPrompt }
            }
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

        using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!resp.IsSuccessStatusCode)
        {
            var errBody = await resp.Content.ReadAsStringAsync(ct);
            var errMsg = TryExtractErrorMessage(errBody) ?? $"HTTP {(int)resp.StatusCode} {resp.ReasonPhrase}";
            throw new InvalidOperationException(errMsg);
        }

        await using var stream = await resp.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(stream);

        while (!reader.EndOfStream && !ct.IsCancellationRequested)
        {
            var line = await reader.ReadLineAsync(ct);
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
                    if (choice.TryGetProperty("delta", out var delta)
                        && delta.TryGetProperty("content", out var content)
                        && content.ValueKind == JsonValueKind.String)
                    {
                        var text = content.GetString();
                        if (!string.IsNullOrEmpty(text))
                        {
                            onChunk(text);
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
