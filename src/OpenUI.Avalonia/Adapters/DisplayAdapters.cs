using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using OpenUI.Avalonia.Reconciler;
using OpenUI.Lang.Values;

namespace OpenUI.Avalonia.Adapters;

internal sealed class TextAdapter : IComponentAdapter
{
    public string ComponentType => "Text";

    public Control Create(OpenUIComponent node, RenderContext ctx)
        => new TextBlock { TextWrapping = TextWrapping.Wrap };

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not TextBlock tb) return;
        tb.Text = node.GetString("text");

        var size = node.GetString("size", "body").ToLowerInvariant();
        tb.FontSize = size switch
        {
            "xl" or "h1" => 18,
            "large" or "lg" or "h2" => 16,
            "h3" => 15,
            "small" or "sm" or "caption" => 12,
            "xs" => 11,
            _ => 14
        };

        var weight = node.GetString("weight", "").ToLowerInvariant();
        tb.FontWeight = weight switch
        {
            "bold" => FontWeight.Bold,
            "semibold" or "medium" => FontWeight.SemiBold,
            _ => FontWeight.Normal
        };

        var tone = node.GetString("tone", "default").ToLowerInvariant();
        tb.Foreground = tone switch
        {
            "muted" or "secondary" => ctx.Theme.TextSecondary,
            "success" => ctx.Theme.SuccessText,
            "warning" => ctx.Theme.WarningText,
            "danger" or "error" => ctx.Theme.DangerText,
            "accent" or "info" => ctx.Theme.InfoText,
            _ => ctx.Theme.TextPrimary
        };
    }
}

internal sealed class MetricAdapter : IComponentAdapter
{
    public string ComponentType { get; }

    public MetricAdapter(string componentType = "Metric")
    {
        ComponentType = componentType;
    }

    public Control Create(OpenUIComponent node, RenderContext ctx)
    {
        var label = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap };
        var value = new TextBlock { FontSize = 24, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap };
        var delta = new TextBlock { FontSize = 12, FontWeight = FontWeight.Medium, IsVisible = false };

        return new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(14, 12),
            Child = new StackPanel
            {
                Spacing = 4,
                Children = { label, value, delta }
            }
        };
    }

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not Border border || border.Child is not StackPanel panel || panel.Children.Count < 3) return;
        border.Background = ctx.Theme.SunkBackground;
        border.BorderBrush = ctx.Theme.BorderBrush;

        if (panel.Children[0] is TextBlock lbl)
        {
            lbl.Text = node.GetString("label");
            lbl.Foreground = ctx.Theme.TextSecondary;
        }
        if (panel.Children[1] is TextBlock val)
        {
            val.Text = node.GetString("value");
            val.Foreground = ctx.Theme.TextPrimary;
        }
        if (panel.Children[2] is TextBlock d)
        {
            var deltaText = node.GetString("delta");
            d.Text = deltaText;
            d.IsVisible = !string.IsNullOrWhiteSpace(deltaText);
            var trend = node.GetString("trend", "").ToLowerInvariant();
            if (trend == "down" || deltaText.StartsWith('-'))
                d.Foreground = ctx.Theme.DangerText;
            else if (trend == "up" || deltaText.StartsWith('+'))
                d.Foreground = ctx.Theme.SuccessText;
            else
                d.Foreground = ctx.Theme.TextSecondary;
        }
    }
}

internal sealed class TagAdapter : IComponentAdapter
{
    public string ComponentType { get; }
    public TagAdapter(string componentType = "Tag") => ComponentType = componentType;

    public Control Create(OpenUIComponent node, RenderContext ctx)
    {
        return new Border
        {
            CornerRadius = new CornerRadius(999),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 3),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = new TextBlock { FontSize = 11, FontWeight = FontWeight.SemiBold }
        };
    }

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not Border border || border.Child is not TextBlock tb) return;
        var variant = node.GetString("variant", "info");
        var (bg, br, fg) = ctx.Theme.Semantic(variant);
        border.Background = bg;
        border.BorderBrush = br;
        tb.Foreground = fg;
        tb.Text = node.GetString("text");
    }
}

internal sealed class CalloutAdapter : IComponentAdapter
{
    public string ComponentType { get; }

    public CalloutAdapter(string componentType = "Callout") => ComponentType = componentType;

    public Control Create(OpenUIComponent node, RenderContext ctx)
    {
        var title = new TextBlock { FontSize = 13, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        var body = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, IsVisible = false };
        return new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(3, 1, 1, 1),
            Padding = new Thickness(12, 10),
            Child = new StackPanel { Spacing = 3, Children = { title, body } }
        };
    }

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not Border border || border.Child is not StackPanel panel || panel.Children.Count < 2) return;
        var variant = node.GetString("variant", "info");
        var (bg, br, fg) = ctx.Theme.Semantic(variant);
        border.Background = bg;
        border.BorderBrush = br;

        if (panel.Children[0] is TextBlock title)
        {
            title.Text = node.GetString("title");
            title.Foreground = fg;
        }
        if (panel.Children[1] is TextBlock desc)
        {
            var text = node.GetString("description");
            desc.Text = text;
            desc.Foreground = ctx.Theme.TextPrimary;
            desc.IsVisible = !string.IsNullOrWhiteSpace(text);
        }
    }
}

internal sealed class ProgressBarAdapter : IComponentAdapter
{
    public string ComponentType { get; }
    public ProgressBarAdapter(string componentType = "ProgressBar") => ComponentType = componentType;

    public Control Create(OpenUIComponent node, RenderContext ctx)
    {
        var label = new TextBlock { FontSize = 12, IsVisible = false };
        var bar = new ProgressBar { Minimum = 0, Maximum = 100, Height = 8 };
        return new StackPanel { Spacing = 4, Children = { label, bar } };
    }

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not StackPanel panel || panel.Children.Count < 2) return;
        var val = node.GetNumber("value") ?? 0;
        var max = node.GetNumber("max") ?? 100;
        var lblText = node.GetString("label");

        if (panel.Children[0] is TextBlock lbl)
        {
            lbl.Text = string.IsNullOrWhiteSpace(lblText) ? "" : $"{lblText} ({val:0.#}/{max:0.#})";
            lbl.Foreground = ctx.Theme.TextSecondary;
            lbl.IsVisible = !string.IsNullOrWhiteSpace(lblText);
        }
        if (panel.Children[1] is ProgressBar pb)
        {
            pb.Maximum = max > 0 ? max : 100;
            pb.Value = Math.Clamp(val, 0, pb.Maximum);
            pb.Foreground = ctx.Theme.Accent;
        }
    }
}

internal sealed class CodeBlockAdapter : IComponentAdapter
{
    public string ComponentType => "CodeBlock";

    public Control Create(OpenUIComponent node, RenderContext ctx)
    {
        var lang = new TextBlock { FontSize = 11, FontWeight = FontWeight.SemiBold, IsVisible = false };
        var code = new TextBlock
        {
            FontFamily = new FontFamily("Cascadia Code, Consolas, monospace"),
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap
        };
        return new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 10),
            Child = new StackPanel { Spacing = 6, Children = { lang, code } }
        };
    }

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not Border border || border.Child is not StackPanel panel || panel.Children.Count < 2) return;
        border.Background = ctx.Theme.SunkBackground;
        border.BorderBrush = ctx.Theme.BorderBrush;

        if (panel.Children[0] is TextBlock lang)
        {
            var l = node.GetString("language");
            lang.Text = l;
            lang.Foreground = ctx.Theme.TextMuted;
            lang.IsVisible = !string.IsNullOrWhiteSpace(l);
        }
        if (panel.Children[1] is TextBlock code)
        {
            code.Text = node.GetString("code");
            code.Foreground = ctx.Theme.TextPrimary;
        }
    }
}

internal sealed class TableAdapter : IComponentAdapter
{
    public string ComponentType => "Table";

    public Control Create(OpenUIComponent node, RenderContext ctx)
    {
        return new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            ClipToBounds = true,
            Child = new Grid()
        };
    }

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not Border border || border.Child is not Grid grid) return;
        border.Background = ctx.Theme.CardBackground;
        border.BorderBrush = ctx.Theme.BorderBrush;

        var cols = node.GetComponents("columns").ToList();
        var colDefs = new List<(string Label, string Key, int Index)>();
        for (var i = 0; i < cols.Count; i++)
        {
            var c = cols[i];
            var lbl = c.GetString("label", $"Col {i + 1}");
            var key = c.GetString("key", "");
            colDefs.Add((lbl, key, i));
        }

        var rows = new List<List<string>>();
        if (node.Props.TryGetValue("rows", out var rowsVal) && rowsVal is OpenUIArray rowArr)
        {
            foreach (var r in rowArr.Items)
            {
                var cells = new List<string>();
                if (r is OpenUIArray ra)
                {
                    for (var ci = 0; ci < colDefs.Count; ci++)
                        cells.Add(ci < ra.Items.Count ? ra.Items[ci].ToDisplayString() : "");
                }
                else if (r is OpenUIObject ro)
                {
                    for (var ci = 0; ci < colDefs.Count; ci++)
                    {
                        var key = string.IsNullOrEmpty(colDefs[ci].Key) ? colDefs[ci].Label : colDefs[ci].Key;
                        cells.Add(ro.Properties.TryGetValue(key, out var cv) ? cv.ToDisplayString() : "");
                    }
                }
                rows.Add(cells);
            }
        }

        grid.Children.Clear();
        grid.ColumnDefinitions.Clear();
        grid.RowDefinitions.Clear();

        if (colDefs.Count == 0) return;

        foreach (var _ in colDefs)
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));

        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (var ci = 0; ci < colDefs.Count; ci++)
        {
            var hdr = new Border
            {
                Background = ctx.Theme.SunkBackground,
                BorderBrush = ctx.Theme.DividerBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(10, 8),
                Child = new TextBlock
                {
                    Text = colDefs[ci].Label,
                    FontSize = 12,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = ctx.Theme.TextSecondary
                }
            };
            Grid.SetRow(hdr, 0);
            Grid.SetColumn(hdr, ci);
            grid.Children.Add(hdr);
        }

        for (var ri = 0; ri < rows.Count; ri++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            for (var ci = 0; ci < colDefs.Count; ci++)
            {
                var cell = new Border
                {
                    BorderBrush = ctx.Theme.DividerBrush,
                    BorderThickness = new Thickness(0, 0, 0, ri == rows.Count - 1 ? 0 : 1),
                    Padding = new Thickness(10, 7),
                    Child = new TextBlock
                    {
                        Text = ci < rows[ri].Count ? rows[ri][ci] : "",
                        FontSize = 12,
                        Foreground = ctx.Theme.TextPrimary,
                        TextWrapping = TextWrapping.Wrap
                    }
                };
                Grid.SetRow(cell, ri + 1);
                Grid.SetColumn(cell, ci);
                grid.Children.Add(cell);
            }
        }
    }
}

internal sealed class ColAdapter : IComponentAdapter
{
    public string ComponentType => "Col";
    public Control Create(OpenUIComponent node, RenderContext ctx) => new Border { IsVisible = false };
    public void Update(Control control, OpenUIComponent node, RenderContext ctx) { }
}

internal sealed class ImageAdapter : IComponentAdapter
{
    private const int MaxImageBytes = 10 * 1024 * 1024;

    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(15)
    };

    private static readonly ConcurrentDictionary<string, byte[]> BytesCache = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, Task<byte[]?>> InFlight = new(StringComparer.Ordinal);

    static ImageAdapter()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
        Http.DefaultRequestHeaders.Accept.ParseAdd("image/jpeg,image/png,image/webp,image/gif,image/*;q=0.8");
    }

    public string ComponentType { get; }

    public ImageAdapter(string componentType = "Image") => ComponentType = componentType;

    public Control Create(OpenUIComponent node, RenderContext ctx)
    {
        var placeholder = new TextBlock
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(12)
        };

        var image = new global::Avalonia.Controls.Image
        {
            Stretch = Stretch.UniformToFill,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };

        var frame = new Border
        {
            CornerRadius = new CornerRadius(8),
            ClipToBounds = true,
            BorderThickness = new Thickness(1),
            Child = new Grid
            {
                Children = { placeholder, image }
            }
        };

        var caption = new TextBlock
        {
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
            IsVisible = false
        };

        return new StackPanel
        {
            Spacing = 6,
            Children = { frame, caption }
        };
    }

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not StackPanel panel || panel.Children.Count < 2) return;
        if (panel.Children[0] is not Border frame || frame.Child is not Grid grid || grid.Children.Count < 2) return;
        if (grid.Children[0] is not TextBlock placeholder || grid.Children[1] is not global::Avalonia.Controls.Image image) return;
        if (panel.Children[1] is not TextBlock caption) return;

        var src = node.GetString("src").Trim();
        var alt = node.GetString("alt");
        var height = Math.Clamp(node.GetNumber("height") ?? 220, 60, 520);

        frame.Height = height;
        frame.Background = ctx.Theme.SunkBackground;
        frame.BorderBrush = ctx.Theme.BorderBrush;
        placeholder.Foreground = ctx.Theme.TextMuted;

        caption.Text = alt;
        caption.Foreground = ctx.Theme.TextSecondary;
        caption.IsVisible = !string.IsNullOrWhiteSpace(alt);

        if (string.IsNullOrWhiteSpace(src) || (ctx.IsStreaming && string.IsNullOrWhiteSpace(alt)))
        {
            placeholder.Text = string.IsNullOrWhiteSpace(alt) ? "Loading image..." : alt;
            placeholder.IsVisible = true;
            return;
        }

        if (image.Tag as string == src)
        {
            return;
        }

        image.Tag = src;
        image.Source = null;
        placeholder.IsVisible = true;
        placeholder.Text = "Loading image...";

        if (BytesCache.TryGetValue(src, out var cachedBytes))
        {
            TryApplyBitmap(image, placeholder, alt, cachedBytes);
            return;
        }

        var task = InFlight.GetOrAdd(src, DownloadBytesAsync);
        _ = task.ContinueWith(t =>
        {
            var bytes = t.Status == TaskStatus.RanToCompletion ? t.Result : null;
            Dispatcher.UIThread.Post(() =>
            {
                if (image.Tag as string != src) return;
                TryApplyBitmap(image, placeholder, alt, bytes);
            });
        }, TaskScheduler.Default);
    }

    private static void TryApplyBitmap(
        global::Avalonia.Controls.Image image,
        TextBlock placeholder,
        string alt,
        byte[]? bytes)
    {
        if (bytes is { Length: > 0 })
        {
            try
            {
                using var ms = new MemoryStream(bytes);
                image.Source = new Bitmap(ms);
                placeholder.IsVisible = false;
                return;
            }
            catch
            {
                // Unsupported format or corrupt image payload; fall through to placeholder.
            }
        }

        image.Source = null;
        placeholder.IsVisible = true;
        placeholder.Text = string.IsNullOrWhiteSpace(alt) ? "Image unavailable" : $"Image unavailable: {alt}";
    }

    private static async Task<byte[]?> DownloadBytesAsync(string url)
    {
        try
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                return null;
            }

            using var resp = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return null;

            if (resp.Content.Headers.ContentLength is long len && len > MaxImageBytes)
            {
                return null;
            }

            var bytes = await resp.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
            if (bytes.Length == 0 || bytes.Length > MaxImageBytes) return null;

            BytesCache.TryAdd(url, bytes);
            return bytes;
        }
        catch
        {
            return null;
        }
        finally
        {
            InFlight.TryRemove(url, out _);
        }
    }
}
