using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using OpenUI.Avalonia.Styling;
using OpenUI.Lang.Runtime;
using OpenUI.Lang.Values;

namespace OpenUI.Avalonia.Reconciler;

public interface IComponentAdapter
{
    string ComponentType { get; }
    Control Create(OpenUIComponent node, RenderContext ctx);
    void Update(Control control, OpenUIComponent node, RenderContext ctx);
}

public sealed class AvaloniaComponentRegistry
{
    private readonly Dictionary<string, IComponentAdapter> _adapters = new(StringComparer.Ordinal);

    public int Count => _adapters.Count;

    public AvaloniaComponentRegistry Register(IComponentAdapter adapter)
    {
        _adapters[adapter.ComponentType] = adapter;
        return this;
    }

    public bool TryGet(string componentType, out IComponentAdapter? adapter)
        => _adapters.TryGetValue(componentType, out adapter);

    public IEnumerable<string> RegisteredTypes => _adapters.Keys;
}

public sealed class RenderContext
{
    public required OpenUIRuntime Runtime { get; init; }
    public required OpenUITheme Theme { get; init; }
    public required VisualReconciler Reconciler { get; init; }
    public required HashSet<string> VisitedKeys { get; init; }
    public string? CurrentFormName { get; init; }
    public bool IsStreaming { get; init; }
    public string CurrentPath { get; init; } = "root";

    public Control ReconcileChild(OpenUIComponent child, string parentKey, int index, string? formNameOverride = null)
    {
        var childCtx = formNameOverride == null || formNameOverride == CurrentFormName
            ? this
            : new RenderContext
            {
                Runtime = Runtime,
                Theme = Theme,
                Reconciler = Reconciler,
                VisitedKeys = VisitedKeys,
                CurrentFormName = formNameOverride,
                IsStreaming = IsStreaming,
                CurrentPath = CurrentPath
            };

        return Reconciler.ReconcileNode(child, parentKey, index, childCtx);
    }

    public void ReconcilePanelChildren(Panel panel, IEnumerable<OpenUIComponent> children, string parentKey, string? formNameOverride = null)
    {
        var desired = new List<Control>();
        var desiredSet = new HashSet<Control>(ReferenceEqualityComparer.Instance);
        var idx = 0;
        foreach (var child in children)
        {
            var ctrl = ReconcileChild(child, parentKey, idx++, formNameOverride);
            if (desiredSet.Add(ctrl))
            {
                desired.Add(ctrl);
            }
        }

        if (panel.Children.Count == desired.Count)
        {
            var identical = true;
            for (var i = 0; i < desired.Count; i++)
            {
                if (!ReferenceEquals(panel.Children[i], desired[i]))
                {
                    identical = false;
                    break;
                }
            }
            if (identical) return;
        }

        for (var i = panel.Children.Count - 1; i >= 0; i--)
        {
            if (!desiredSet.Contains(panel.Children[i]))
            {
                panel.Children.RemoveAt(i);
            }
        }

        for (var i = 0; i < desired.Count; i++)
        {
            var target = desired[i];
            if (i < panel.Children.Count && ReferenceEquals(panel.Children[i], target))
            {
                continue;
            }

            var existingIdx = panel.Children.IndexOf(target);
            if (existingIdx >= 0)
            {
                panel.Children.RemoveAt(existingIdx);
            }
            VisualReconciler.DetachFromParent(target, panel);
            panel.Children.Insert(i, target);
        }

        while (panel.Children.Count > desired.Count)
        {
            panel.Children.RemoveAt(panel.Children.Count - 1);
        }
    }
}

/// <summary>
/// Retained-mode visual reconciler that maps OpenUI component trees onto persistent Avalonia controls
/// keyed by statement ID + tree path, preserving keyboard focus, caret position, and user input across
/// live streaming updates and edit-mode patches.
/// </summary>
public sealed class VisualReconciler
{
    private readonly AvaloniaComponentRegistry _registry;
    private readonly Dictionary<string, (string Type, Control Control)> _cache = new(StringComparer.Ordinal);
    private readonly FallbackComponentAdapter _fallback = new();

    public VisualReconciler(AvaloniaComponentRegistry registry)
    {
        _registry = registry;
    }

    public int CachedControlCount => _cache.Count;

    public Control? ReconcileRoot(OpenUIComponent? root, OpenUIRuntime runtime, OpenUITheme theme, bool isStreaming)
    {
        if (root == null)
        {
            _cache.Clear();
            return null;
        }

        var visited = new HashSet<string>(StringComparer.Ordinal);
        var ctx = new RenderContext
        {
            Runtime = runtime,
            Theme = theme,
            Reconciler = this,
            VisitedKeys = visited,
            CurrentFormName = null,
            IsStreaming = isStreaming
        };

        var rootControl = ReconcileNode(root, "root", 0, ctx);

        if (_cache.Count > visited.Count)
        {
            var staleKeys = _cache.Keys.Where(k => !visited.Contains(k)).ToList();
            foreach (var key in staleKeys)
            {
                _cache.Remove(key);
            }
        }

        return rootControl;
    }

    internal static void DetachFromParent(Control control, object? intendedParent)
    {
        var parent = control.Parent;
        if (parent == null || ReferenceEquals(parent, intendedParent)) return;

        if (parent is Panel oldPanel)
        {
            oldPanel.Children.Remove(control);
        }
        else if (parent is Decorator oldDec && ReferenceEquals(oldDec.Child, control))
        {
            oldDec.Child = null;
        }
        else if (parent is ContentControl oldCc && ReferenceEquals(oldCc.Content, control))
        {
            oldCc.Content = null;
        }
    }

    internal Control ReconcileNode(OpenUIComponent node, string parentKey, int index, RenderContext ctx)
    {
        var baseKey = !string.IsNullOrEmpty(node.StatementId)
            ? $"{parentKey}/@{node.StatementId}:{node.Type}"
            : $"{parentKey}/#{index}:{node.Type}";

        var key = baseKey;
        if (ctx.VisitedKeys.Contains(key))
        {
            var dup = 1;
            while (ctx.VisitedKeys.Contains($"{baseKey}~{dup}"))
            {
                dup++;
            }
            key = $"{baseKey}~{dup}";
        }

        ctx.VisitedKeys.Add(key);

        var nodeCtx = new RenderContext
        {
            Runtime = ctx.Runtime,
            Theme = ctx.Theme,
            Reconciler = ctx.Reconciler,
            VisitedKeys = ctx.VisitedKeys,
            CurrentFormName = ctx.CurrentFormName,
            IsStreaming = ctx.IsStreaming,
            CurrentPath = key
        };

        var adapter = _registry.TryGet(node.Type, out var registered) && registered != null
            ? registered
            : _fallback;

        if (_cache.TryGetValue(key, out var existing) && existing.Type == node.Type)
        {
            adapter.Update(existing.Control, node, nodeCtx);
            return existing.Control;
        }

        var created = adapter.Create(node, nodeCtx);
        adapter.Update(created, node, nodeCtx);
        _cache[key] = (node.Type, created);
        return created;
    }

    public void Clear() => _cache.Clear();

    private sealed class FallbackComponentAdapter : IComponentAdapter
    {
        public string ComponentType => "__Fallback";

        public Control Create(OpenUIComponent node, RenderContext ctx)
        {
            return new Border
            {
                CornerRadius = new global::Avalonia.CornerRadius(6),
                Padding = new global::Avalonia.Thickness(10, 8),
                BorderThickness = new global::Avalonia.Thickness(1),
                Child = new TextBlock
                {
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap
                }
            };
        }

        public void Update(Control control, OpenUIComponent node, RenderContext ctx)
        {
            if (control is Border border && border.Child is TextBlock tb)
            {
                border.Background = ctx.Theme.SunkBackground;
                border.BorderBrush = ctx.Theme.BorderBrush;
                tb.Foreground = ctx.Theme.TextMuted;
                tb.Text = $"[{node.Type}]";
            }
        }
    }
}
