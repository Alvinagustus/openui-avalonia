using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using OpenUI.Avalonia.Reconciler;
using OpenUI.Lang.Values;

namespace OpenUI.Avalonia.Adapters;

internal sealed class TextContentAdapter : IComponentAdapter
{
    public string ComponentType => "TextContent";

    public Control Create(OpenUIComponent node, RenderContext ctx)
        => new TextBlock { TextWrapping = TextWrapping.Wrap };

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not TextBlock tb) return;
        tb.Text = node.GetString("text");
        var size = node.GetString("size", "default").ToLowerInvariant();
        (tb.FontSize, tb.FontWeight, tb.Foreground) = size switch
        {
            "small" => (12, FontWeight.Normal, ctx.Theme.TextSecondary),
            "small-heavy" => (12, FontWeight.SemiBold, ctx.Theme.TextPrimary),
            "large" => (17, FontWeight.Normal, ctx.Theme.TextPrimary),
            "large-heavy" => (18, FontWeight.Bold, ctx.Theme.TextPrimary),
            _ => (14, FontWeight.Normal, ctx.Theme.TextPrimary)
        };
    }
}

internal sealed class MarkdownAdapter : IComponentAdapter
{
    public string ComponentType { get; }

    public MarkdownAdapter(string componentType = "MarkDownRenderer") => ComponentType = componentType;

    public Control Create(OpenUIComponent node, RenderContext ctx)
        => new StackPanel { Orientation = Orientation.Vertical, Spacing = 6 };

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not StackPanel panel) return;
        var text = node.GetString("textMarkdown", node.GetString("text", node.GetString("content")));
        panel.Children.Clear();
        if (string.IsNullOrEmpty(text)) return;

        var lines = text.Replace("\r\n", "\n").Split('\n');
        var inCode = false;
        var codeLines = new List<string>();

        foreach (var raw in lines)
        {
            if (raw.TrimStart().StartsWith("```", StringComparison.Ordinal))
            {
                if (inCode)
                {
                    panel.Children.Add(BuildCodeBorder(string.Join('\n', codeLines), ctx));
                    codeLines.Clear();
                    inCode = false;
                }
                else
                {
                    inCode = true;
                }
                continue;
            }

            if (inCode)
            {
                codeLines.Add(raw);
                continue;
            }

            var line = raw.TrimEnd();
            if (string.IsNullOrWhiteSpace(line)) continue;

            if (line.StartsWith("### ", StringComparison.Ordinal))
            {
                panel.Children.Add(new TextBlock { Text = line[4..], FontSize = 14, FontWeight = FontWeight.SemiBold, Foreground = ctx.Theme.TextPrimary, TextWrapping = TextWrapping.Wrap });
            }
            else if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                panel.Children.Add(new TextBlock { Text = line[3..], FontSize = 16, FontWeight = FontWeight.Bold, Foreground = ctx.Theme.TextPrimary, TextWrapping = TextWrapping.Wrap });
            }
            else if (line.StartsWith("# ", StringComparison.Ordinal))
            {
                panel.Children.Add(new TextBlock { Text = line[2..], FontSize = 19, FontWeight = FontWeight.Bold, Foreground = ctx.Theme.TextPrimary, TextWrapping = TextWrapping.Wrap });
            }
            else if (line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal))
            {
                panel.Children.Add(new TextBlock { Text = "• " + StripInlineMarkdown(line[2..]), FontSize = 13, Foreground = ctx.Theme.TextPrimary, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 0, 0, 0) });
            }
            else
            {
                panel.Children.Add(new TextBlock { Text = StripInlineMarkdown(line), FontSize = 13.5, Foreground = ctx.Theme.TextPrimary, TextWrapping = TextWrapping.Wrap });
            }
        }

        if (inCode && codeLines.Count > 0)
        {
            panel.Children.Add(BuildCodeBorder(string.Join('\n', codeLines), ctx));
        }
    }

    private static string StripInlineMarkdown(string s)
        => s.Replace("**", "", StringComparison.Ordinal).Replace("`", "", StringComparison.Ordinal);

    private static Control BuildCodeBorder(string code, RenderContext ctx) => new Border
    {
        CornerRadius = new CornerRadius(6),
        BorderThickness = new Thickness(1),
        BorderBrush = ctx.Theme.BorderBrush,
        Background = ctx.Theme.SunkBackground,
        Padding = new Thickness(10, 8),
        Child = new TextBlock
        {
            Text = code,
            FontFamily = new FontFamily("Cascadia Mono, Consolas, Menlo, monospace"),
            FontSize = 12,
            Foreground = ctx.Theme.TextPrimary,
            TextWrapping = TextWrapping.Wrap
        }
    };
}

internal sealed class ImageGalleryAdapter : IComponentAdapter
{
    public string ComponentType => "ImageGallery";

    public Control Create(OpenUIComponent node, RenderContext ctx)
        => new WrapPanel { Orientation = Orientation.Horizontal };

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not WrapPanel wrap) return;

        var imgAdapter = new ImageAdapter();
        var height = node.GetNumber("height") ?? 150;
        var items = new List<OpenUIComponent>();

        if (node.Props.TryGetValue("images", out var val) && val is OpenUIArray arr)
        {
            var idx = 0;
            foreach (var item in arr.Items)
            {
                idx++;
                if (item is OpenUIComponent comp)
                {
                    items.Add(comp);
                }
                else if (item is OpenUIObject obj)
                {
                    var props = new Dictionary<string, OpenUIValue>(obj.Properties, StringComparer.Ordinal);
                    if (!props.ContainsKey("height")) props["height"] = new OpenUINumber(height);
                    items.Add(new OpenUIComponent("Image", props, $"{node.StatementId ?? "gal"}:{idx}"));
                }
                else if (item is OpenUIString str)
                {
                    var props = new Dictionary<string, OpenUIValue>(StringComparer.Ordinal)
                    {
                        ["src"] = str,
                        ["height"] = new OpenUINumber(height)
                    };
                    items.Add(new OpenUIComponent("Image", props, $"{node.StatementId ?? "gal"}:{idx}"));
                }
            }
        }

        while (wrap.Children.Count > items.Count)
            wrap.Children.RemoveAt(wrap.Children.Count - 1);

        for (var i = 0; i < items.Count; i++)
        {
            Control tile;
            if (i < wrap.Children.Count)
            {
                tile = wrap.Children[i];
            }
            else
            {
                tile = imgAdapter.Create(items[i], ctx);
                tile.Width = 220;
                tile.Margin = new Thickness(0, 0, 10, 10);
                wrap.Children.Add(tile);
            }
            imgAdapter.Update(tile, items[i], ctx);
        }
    }
}

internal sealed class TagBlockAdapter : IComponentAdapter
{
    public string ComponentType => "TagBlock";

    public Control Create(OpenUIComponent node, RenderContext ctx)
        => new WrapPanel { Orientation = Orientation.Horizontal };

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not WrapPanel wrap) return;
        wrap.Children.Clear();
        if (!node.Props.TryGetValue("tags", out var raw) || raw is not OpenUIArray arr) return;

        foreach (var item in arr.Items)
        {
            var text = item is OpenUIComponent c ? c.GetString("text") : item.ToDisplayString();
            var variant = item is OpenUIComponent vc ? vc.GetString("variant", "neutral") : "neutral";
            var (bg, border, fg) = variant.Equals("neutral", StringComparison.OrdinalIgnoreCase) || variant.Equals("default", StringComparison.OrdinalIgnoreCase)
                ? (ctx.Theme.SunkBackground, ctx.Theme.BorderBrush, ctx.Theme.TextSecondary)
                : ctx.Theme.Semantic(variant);
            wrap.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(999),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 4),
                Margin = new Thickness(0, 0, 6, 6),
                Background = bg,
                BorderBrush = border,
                Child = new TextBlock { Text = text, FontSize = 11.5, FontWeight = FontWeight.Medium, Foreground = fg }
            });
        }
    }
}

internal sealed class ListBlockAdapter : IComponentAdapter
{
    public string ComponentType => "ListBlock";

    public Control Create(OpenUIComponent node, RenderContext ctx)
        => new StackPanel { Orientation = Orientation.Vertical, Spacing = 8 };

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not StackPanel panel) return;
        ctx.ReconcilePanelChildren(panel, node.GetComponents("items"), ctx.CurrentPath);
    }
}

internal sealed class ListItemAdapter : IComponentAdapter
{
    public string ComponentType => "ListItem";

    public Control Create(OpenUIComponent node, RenderContext ctx)
    {
        var title = new TextBlock { FontSize = 13.5, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        var subtitle = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, IsVisible = false };
        var textStack = new StackPanel { Spacing = 2, Children = { title, subtitle } };

        var btn = new Button
        {
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 5),
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            IsVisible = false
        };
        btn.Click += async (_, _) =>
        {
            if (btn.Tag is not (RenderContext curCtx, OpenUIComponent curNode)) return;
            if (curNode.Props.TryGetValue("action", out var act) && act is OpenUIActionList list)
                await ActionDispatchHelper.SafeExecuteAsync(curCtx, list.Actions);
        };

        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto")
        };
        Grid.SetColumn(textStack, 0);
        btn.Margin = new Thickness(12, 0, 0, 0);
        Grid.SetColumn(btn, 1);
        grid.Children.Add(textStack);
        grid.Children.Add(btn);

        return new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 10),
            Child = grid
        };
    }

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not Border b || b.Child is not Grid g) return;
        b.Background = ctx.Theme.SunkBackground;
        b.BorderBrush = ctx.Theme.BorderBrush;

        if (g.Children[0] is StackPanel ts && ts.Children[0] is TextBlock title && ts.Children[1] is TextBlock sub)
        {
            title.Text = node.GetString("title");
            title.Foreground = ctx.Theme.TextPrimary;
            var s = node.GetString("subtitle");
            sub.Text = s;
            sub.Foreground = ctx.Theme.TextSecondary;
            sub.IsVisible = !string.IsNullOrWhiteSpace(s);
        }

        if (g.Children[1] is Button btn)
        {
            btn.Tag = (ctx, node);
            var lbl = node.GetString("actionLabel");
            btn.Content = lbl;
            btn.Background = ctx.Theme.CardBackground;
            btn.Foreground = ctx.Theme.TextPrimary;
            btn.BorderBrush = ctx.Theme.BorderBrush;
            btn.BorderThickness = new Thickness(1);
            btn.IsVisible = !string.IsNullOrWhiteSpace(lbl);
        }
    }
}

internal sealed class AccordionAdapter : IComponentAdapter
{
    public string ComponentType { get; }
    private readonly string _itemsProp;

    public AccordionAdapter(string componentType = "Accordion", string itemsProp = "items")
    {
        ComponentType = componentType;
        _itemsProp = itemsProp;
    }

    public Control Create(OpenUIComponent node, RenderContext ctx)
        => new StackPanel { Orientation = Orientation.Vertical, Spacing = 8 };

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not StackPanel panel) return;
        var items = node.GetComponents(_itemsProp).ToList();
        if (items.Count == 0 && _itemsProp != "sections")
            items = node.GetComponents("sections").ToList();
        ctx.ReconcilePanelChildren(panel, items, ctx.CurrentPath);
    }
}

internal sealed class AccordionItemAdapter : IComponentAdapter
{
    public string ComponentType { get; }

    public AccordionItemAdapter(string componentType = "AccordionItem") => ComponentType = componentType;

    public Control Create(OpenUIComponent node, RenderContext ctx)
    {
        return new Expander
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 8),
            Content = new StackPanel { Orientation = Orientation.Vertical, Spacing = 8 }
        };
    }

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not Expander exp || exp.Content is not StackPanel panel) return;
        exp.Background = ctx.Theme.SunkBackground;
        exp.BorderBrush = ctx.Theme.BorderBrush;
        exp.Foreground = ctx.Theme.TextPrimary;
        exp.Header = node.GetString("trigger", node.GetString("title", node.GetString("value", "Section")));
        if (node.Props.ContainsKey("isFolded"))
        {
            exp.IsExpanded = !node.GetBool("isFolded", false);
        }
        var children = node.GetComponents("content").ToList();
        if (children.Count == 0) children = node.GetComponents("children").ToList();
        ctx.ReconcilePanelChildren(panel, children, ctx.CurrentPath);
    }
}

internal sealed class StepsAdapter : IComponentAdapter
{
    public string ComponentType => "Steps";

    public Control Create(OpenUIComponent node, RenderContext ctx)
        => new StackPanel { Orientation = Orientation.Vertical, Spacing = 10 };

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not StackPanel panel) return;
        var items = node.GetComponents("items").ToList();
        ctx.ReconcilePanelChildren(panel, items, ctx.CurrentPath);

        for (var i = 0; i < panel.Children.Count; i++)
        {
            if (panel.Children[i] is Grid g && g.Children.Count > 0 && g.Children[0] is Border badge && badge.Child is TextBlock num)
            {
                num.Text = (i + 1).ToString();
            }
        }
    }
}

internal sealed class StepsItemAdapter : IComponentAdapter
{
    public string ComponentType => "StepsItem";

    public Control Create(OpenUIComponent node, RenderContext ctx)
    {
        var numText = new TextBlock { Text = "1", FontSize = 12, FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var badge = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), VerticalAlignment = VerticalAlignment.Top, Child = numText };
        var title = new TextBlock { FontSize = 13.5, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        var details = new TextBlock { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, IsVisible = false };
        var right = new StackPanel { Spacing = 3, Margin = new Thickness(10, 0, 0, 0), Children = { title, details } };

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        Grid.SetColumn(badge, 0);
        Grid.SetColumn(right, 1);
        grid.Children.Add(badge);
        grid.Children.Add(right);
        return grid;
    }

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not Grid g || g.Children.Count < 2) return;
        if (g.Children[0] is Border badge && badge.Child is TextBlock numText)
        {
            badge.Background = ctx.Theme.Accent;
            numText.Foreground = ctx.Theme.AccentForeground;
        }
        if (g.Children[1] is StackPanel right && right.Children[0] is TextBlock title && right.Children[1] is TextBlock details)
        {
            title.Text = node.GetString("title");
            title.Foreground = ctx.Theme.TextPrimary;
            var d = node.GetString("details");
            details.Text = d;
            details.Foreground = ctx.Theme.TextSecondary;
            details.IsVisible = !string.IsNullOrWhiteSpace(d);
        }
    }
}

internal sealed class AvatarAdapter : IComponentAdapter
{
    public string ComponentType => "Avatar";

    public Control Create(OpenUIComponent node, RenderContext ctx)
    {
        var initials = new TextBlock { FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        return new Border { Child = initials, HorizontalAlignment = HorizontalAlignment.Left };
    }

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not Border b || b.Child is not TextBlock tb) return;
        var name = node.GetString("name", "?");
        var size = Math.Clamp(node.GetNumber("size") ?? 36, 24, 96);
        b.Width = size;
        b.Height = size;
        b.CornerRadius = new CornerRadius(size / 2);
        b.Background = ctx.Theme.Accent;

        var trimmed = name.Trim();
        var parts = trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        tb.Text = parts.Length >= 2
            ? $"{char.ToUpperInvariant(parts[0][0])}{char.ToUpperInvariant(parts[^1][0])}"
            : (trimmed.Length > 0 ? char.ToUpperInvariant(trimmed[0]).ToString() : "?");
        tb.FontSize = Math.Max(11, size * 0.38);
        tb.Foreground = ctx.Theme.AccentForeground;
    }
}

internal sealed class LinkAdapter : IComponentAdapter
{
    public string ComponentType => "Link";

    public Control Create(OpenUIComponent node, RenderContext ctx)
    {
        var btn = new Button
        {
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0, 2),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        btn.Click += async (_, _) =>
        {
            if (btn.Tag is not (RenderContext curCtx, string url, string label)) return;
            if (string.IsNullOrWhiteSpace(url)) return;
            var act = new ActionCall("OpenUrl", new OpenUIValue[] { new OpenUIString(url) });
            await ActionDispatchHelper.SafeExecuteAsync(curCtx, new[] { act });
        };
        return btn;
    }

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not Button btn) return;
        var label = node.GetString("label", node.GetString("url", "Open link"));
        var url = node.GetString("url");
        btn.Tag = (ctx, url, label);
        AutomationProperties.SetName(btn, label);
        btn.Content = new TextBlock
        {
            Text = label,
            Foreground = ctx.Theme.Accent,
            TextDecorations = TextDecorations.Underline,
            FontSize = 13.5
        };
    }
}

internal sealed class ButtonsAdapter : IComponentAdapter
{
    public string ComponentType => "Buttons";

    public Control Create(OpenUIComponent node, RenderContext ctx)
        => new WrapPanel { Orientation = Orientation.Horizontal };

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not WrapPanel wrap) return;
        var buttons = node.GetComponents("buttons").ToList();
        if (buttons.Count == 0) buttons = node.GetComponents("children").ToList();
        ctx.ReconcilePanelChildren(wrap, buttons, ctx.CurrentPath);
        foreach (var child in wrap.Children)
        {
            child.Margin = new Thickness(0, 0, 8, 8);
        }
    }
}

internal sealed class FollowUpBlockAdapter : IComponentAdapter
{
    public string ComponentType => "FollowUpBlock";

    public Control Create(OpenUIComponent node, RenderContext ctx)
        => new WrapPanel { Orientation = Orientation.Horizontal };

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not WrapPanel wrap) return;
        ctx.ReconcilePanelChildren(wrap, node.GetComponents("items"), ctx.CurrentPath);
        foreach (var child in wrap.Children)
        {
            child.Margin = new Thickness(0, 0, 8, 8);
        }
    }
}

internal sealed class FollowUpItemAdapter : IComponentAdapter
{
    public string ComponentType => "FollowUpItem";

    public Control Create(OpenUIComponent node, RenderContext ctx)
    {
        var btn = new Button
        {
            CornerRadius = new CornerRadius(999),
            Padding = new Thickness(12, 6),
            BorderThickness = new Thickness(1),
            FontSize = 12
        };
        btn.Click += async (_, _) =>
        {
            if (btn.Tag is not (RenderContext curCtx, string text)) return;
            var act = new ActionCall("ToAssistant", new OpenUIValue[] { new OpenUIString(text) });
            await ActionDispatchHelper.SafeExecuteAsync(curCtx, new[] { act });
        };
        return btn;
    }

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not Button btn) return;
        var text = node.GetString("text");
        btn.Tag = (ctx, text);
        btn.Content = text;
        AutomationProperties.SetName(btn, text);
        btn.Background = ctx.Theme.SunkBackground;
        btn.Foreground = ctx.Theme.TextPrimary;
        btn.BorderBrush = ctx.Theme.BorderBrush;
    }
}

internal sealed class CarouselAdapter : IComponentAdapter
{
    public string ComponentType => "Carousel";

    public Control Create(OpenUIComponent node, RenderContext ctx) => new ScrollViewer
    {
        HorizontalScrollBarVisibility = global::Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
        VerticalScrollBarVisibility = global::Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
        Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 }
    };

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not ScrollViewer sv || sv.Content is not StackPanel panel) return;
        ctx.ReconcilePanelChildren(panel, node.GetComponents("children"), ctx.CurrentPath);
        foreach (var child in panel.Children)
        {
            if (double.IsNaN(child.Width)) child.MinWidth = 240;
        }
    }
}

internal static class ActionDispatchHelper
{
    public static async Task SafeExecuteAsync(RenderContext ctx, IReadOnlyList<ActionCall> actions)
    {
        try
        {
            await ctx.Runtime.ExecuteActionsAsync(actions, ctx.CurrentFormName);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[OpenUI.Avalonia] Action execution error: {ex.Message}");
        }
    }
}
