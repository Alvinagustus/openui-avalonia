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

    public static bool IsConfigured(out string providerLabel)
    {
        var thesys = Environment.GetEnvironmentVariable("THESYS_API_KEY");
        if (!string.IsNullOrWhiteSpace(thesys))
        {
            providerLabel = "Thesys OpenUI Gateway (THESYS_API_KEY)";
            return true;
        }

        var openai = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        if (!string.IsNullOrWhiteSpace(openai))
        {
            providerLabel = "OpenAI-Compatible SSE (OPENAI_API_KEY)";
            return true;
        }

        providerLabel = "No API key set (set THESYS_API_KEY or OPENAI_API_KEY)";
        return false;
    }

    public static async Task StreamAsync(
        string userPrompt,
        Action<string> onChunk,
        CancellationToken ct = default)
    {
        var thesysKey = Environment.GetEnvironmentVariable("THESYS_API_KEY");
        var openaiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        var apiKey = !string.IsNullOrWhiteSpace(thesysKey) ? thesysKey : openaiKey;

        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("Set THESYS_API_KEY or OPENAI_API_KEY in environment variables to stream from a live LLM.");

        var isThesys = !string.IsNullOrWhiteSpace(thesysKey);
        var url = Environment.GetEnvironmentVariable("OPENUI_GATEWAY_URL")
            ?? (isThesys
                ? "https://api.thesys.dev/v1/embed/chat/completions"
                : "https://api.openai.com/v1/chat/completions");

        var model = Environment.GetEnvironmentVariable("OPENUI_MODEL")
            ?? (isThesys
                ? "c1/anthropic/claude-sonnet-4/v-20250617"
                : "gpt-4o-mini");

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
        resp.EnsureSuccessStatusCode();

        await using var stream = await resp.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(stream);

        while (!reader.EndOfStream && !ct.IsCancellationRequested)
        {
            var line = await reader.ReadLineAsync(ct);
            if (string.IsNullOrWhiteSpace(line) || !line.StartsWith("data:", StringComparison.Ordinal))
                continue;

            var data = line.Substring(5).Trim();
            if (data == "[DONE]") break;

            try
            {
                using var doc = JsonDocument.Parse(data);
                if (doc.RootElement.TryGetProperty("choices", out var choices)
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
        }
    }
}
