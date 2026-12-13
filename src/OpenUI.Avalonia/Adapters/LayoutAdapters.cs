using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using OpenUI.Avalonia.Reconciler;
using OpenUI.Lang.Values;

namespace OpenUI.Avalonia.Adapters;

internal sealed class StackAdapter : IComponentAdapter
{
    public string ComponentType => "Stack";

    public Control Create(OpenUIComponent node, RenderContext ctx)
        => new StackPanel { Orientation = Orientation.Vertical, Spacing = 10 };

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not StackPanel panel) return;

        var dir = node.GetString("direction", "column").ToLowerInvariant();
        panel.Orientation = dir is "row" or "horizontal" ? Orientation.Horizontal : Orientation.Vertical;

        var gap = node.GetString("gap", "m").ToLowerInvariant();
        panel.Spacing = gap switch
        {
            "none" or "0" => 0,
            "xs" => 4,
            "s" or "sm" => 6,
            "l" or "lg" => 16,
            "xl" => 24,
            _ => 10
        };

        var align = node.GetString("align", "").ToLowerInvariant();
        if (panel.Orientation == Orientation.Horizontal)
        {
            panel.VerticalAlignment = align switch
            {
                "center" => VerticalAlignment.Center,
                "end" => VerticalAlignment.Bottom,
                "stretch" => VerticalAlignment.Stretch,
                _ => VerticalAlignment.Top
            };
        }
        else
        {
            panel.HorizontalAlignment = align switch
            {
                "center" => HorizontalAlignment.Center,
                "end" => HorizontalAlignment.Right,
                "start" => HorizontalAlignment.Left,
                _ => HorizontalAlignment.Stretch
            };
        }

        ctx.ReconcilePanelChildren(panel, node.GetComponents("children"), ctx.CurrentPath);
    }
}

internal sealed class CardAdapter : IComponentAdapter
{
    public string ComponentType => "Card";

    public Control Create(OpenUIComponent node, RenderContext ctx)
    {
        return new Border
        {
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(16),
            Child = new StackPanel { Orientation = Orientation.Vertical, Spacing = 10 }
        };
    }

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not Border border || border.Child is not StackPanel panel) return;

        var variant = node.GetString("variant", "card").ToLowerInvariant();
        border.Background = variant == "sunk" ? ctx.Theme.SunkBackground : ctx.Theme.CardBackground;
        border.BorderBrush = ctx.Theme.BorderBrush;

        ctx.ReconcilePanelChildren(panel, node.GetComponents("children"), ctx.CurrentPath);
    }
}

internal sealed class CardHeaderAdapter : IComponentAdapter
{
    public string ComponentType => "CardHeader";

    public Control Create(OpenUIComponent node, RenderContext ctx)
    {
        var title = new TextBlock { FontSize = 16, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        var subtitle = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, IsVisible = false };
        return new StackPanel { Spacing = 3, Children = { title, subtitle } };
    }

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not StackPanel panel || panel.Children.Count < 2) return;
        if (panel.Children[0] is TextBlock title)
        {
            title.Text = node.GetString("title");
            title.Foreground = ctx.Theme.TextPrimary;
        }
        if (panel.Children[1] is TextBlock sub)
        {
            var s = node.GetString("subtitle");
            sub.Text = s;
            sub.Foreground = ctx.Theme.TextSecondary;
            sub.IsVisible = !string.IsNullOrWhiteSpace(s);
        }
    }
}

internal sealed class HeaderAdapter : IComponentAdapter
{
    public string ComponentType => "Header";

    public Control Create(OpenUIComponent node, RenderContext ctx)
    {
        var title = new TextBlock { FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap };
        var sub = new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, IsVisible = false };
        return new StackPanel { Spacing = 4, Children = { title, sub } };
    }

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not StackPanel panel || panel.Children.Count < 2) return;
        var level = (int)(node.GetNumber("level") ?? 2);
        if (panel.Children[0] is TextBlock title)
        {
            title.Text = node.GetString("title");
            title.Foreground = ctx.Theme.TextPrimary;
            title.FontSize = level switch { 1 => 22, 3 => 15, 4 => 14, _ => 18 };
        }
        if (panel.Children[1] is TextBlock sub)
        {
            var s = node.GetString("subtitle");
            sub.Text = s;
            sub.Foreground = ctx.Theme.TextSecondary;
            sub.IsVisible = !string.IsNullOrWhiteSpace(s);
        }
    }
}

internal sealed class DividerAdapter : IComponentAdapter
{
    public string ComponentType { get; }

    public DividerAdapter(string componentType = "Divider") => ComponentType = componentType;

    public Control Create(OpenUIComponent node, RenderContext ctx)
        => new Border { Height = 1, Margin = new Thickness(0, 4) };

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is Border b) b.Background = ctx.Theme.DividerBrush;
    }
}

internal sealed class TabsAdapter : IComponentAdapter
{
    public string ComponentType => "Tabs";

    public Control Create(OpenUIComponent node, RenderContext ctx)
        => new TabControl { Margin = new Thickness(0, 4) };

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not TabControl tabControl) return;

        var items = node.GetComponents("items").ToList();
        var parentKey = ctx.CurrentPath;

        while (tabControl.Items.Count > items.Count)
        {
            tabControl.Items.RemoveAt(tabControl.Items.Count - 1);
        }

        for (var i = 0; i < items.Count; i++)
        {
            var itemNode = items[i];
            var reconciled = ctx.ReconcileChild(itemNode, parentKey, i);
            var headerText = itemNode.GetString("label", itemNode.GetString("value", $"Tab {i + 1}"));

            if (i < tabControl.Items.Count && tabControl.Items[i] is TabItem existingTab)
            {
                existingTab.Header = headerText;
                if (!ReferenceEquals(existingTab.Content, reconciled))
                {
                    VisualReconciler.DetachFromParent(reconciled, existingTab);
                    existingTab.Content = reconciled;
                }
            }
            else
            {
                VisualReconciler.DetachFromParent(reconciled, null);
                tabControl.Items.Add(new TabItem
                {
                    Header = headerText,
                    Content = reconciled
                });
            }
        }

        if (tabControl.SelectedIndex < 0 && tabControl.Items.Count > 0)
        {
            tabControl.SelectedIndex = 0;
        }
    }
}

internal sealed class TabItemAdapter : IComponentAdapter
{
    public string ComponentType => "TabItem";

    public Control Create(OpenUIComponent node, RenderContext ctx)
        => new StackPanel { Orientation = Orientation.Vertical, Spacing = 10, Margin = new Thickness(0, 8, 0, 0) };

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not StackPanel panel) return;
        ctx.ReconcilePanelChildren(panel, node.GetComponents("children"), ctx.CurrentPath);
    }
}

internal sealed class ListAdapter : IComponentAdapter
{
    public string ComponentType => "List";

    public Control Create(OpenUIComponent node, RenderContext ctx)
        => new StackPanel { Orientation = Orientation.Vertical, Spacing = 6 };

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not StackPanel panel) return;
        var items = node.GetComponents("items").ToList();
        if (items.Count > 0)
        {
            ctx.ReconcilePanelChildren(panel, items, ctx.CurrentPath);
            return;
        }

        if (node.Props.TryGetValue("items", out var raw) && raw is OpenUIArray arr)
        {
            panel.Children.Clear();
            foreach (var el in arr.Items)
            {
                panel.Children.Add(new TextBlock
                {
                    Text = "• " + el.ToDisplayString(),
                    Foreground = ctx.Theme.TextPrimary,
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 13
                });
            }
        }
    }
}
