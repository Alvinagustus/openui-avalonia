using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using OpenUI.Avalonia.Reconciler;
using OpenUI.Lang.Runtime;
using OpenUI.Lang.Values;

namespace OpenUI.Avalonia.Adapters;

internal sealed class TextBindingState
{
    public required OpenUIRuntime Runtime { get; set; }
    public string? StatementId { get; set; }
    public string? FormName { get; set; }
    public string FieldName { get; set; } = string.Empty;
    public string ComponentType { get; set; } = "input";
    public string? BoundState { get; set; }
    public OpenUIObject? Rules { get; set; }
    public bool IsUpdating { get; set; }
    public bool HasUserEdited { get; set; }
    public required TextBlock ErrorText { get; init; }
    public required IBrush DangerBrush { get; set; }
}

internal static class ValidationHelper
{
    public static string? Validate(OpenUIObject? rules, string value)
    {
        if (rules == null) return null;

        if (rules.Properties.TryGetValue("required", out var req) && req.ToBoolean() && string.IsNullOrWhiteSpace(value))
            return "This field is required.";

        if (rules.Properties.TryGetValue("minLength", out var minL) && minL is OpenUINumber minNum && value.Length < (int)minNum.Value)
            return $"Must be at least {(int)minNum.Value} characters.";

        if (rules.Properties.TryGetValue("maxLength", out var maxL) && maxL is OpenUINumber maxNum && value.Length > (int)maxNum.Value)
            return $"Must be at most {(int)maxNum.Value} characters.";

        if (rules.Properties.TryGetValue("email", out var em) && em.ToBoolean() && !string.IsNullOrEmpty(value))
        {
            if (!Regex.IsMatch(value, @"^[^@\s]+@[^@\s]+\.[^@\s]+$"))
                return "Enter a valid email address.";
        }

        if (rules.Properties.TryGetValue("pattern", out var pat) && !string.IsNullOrEmpty(value))
        {
            var pStr = pat.ToDisplayString();
            if (!string.IsNullOrEmpty(pStr) && !Regex.IsMatch(value, pStr))
                return "Value does not match required format.";
        }

        return null;
    }

    public static void ApplyError(TextBindingState state, string value)
    {
        var err = Validate(state.Rules, value);
        state.ErrorText.Text = err ?? string.Empty;
        state.ErrorText.Foreground = state.DangerBrush;
        state.ErrorText.IsVisible = !string.IsNullOrEmpty(err);
    }
}

internal sealed class ButtonAdapter : IComponentAdapter
{
    public string ComponentType => "Button";

    public Control Create(OpenUIComponent node, RenderContext ctx)
    {
        var btn = new Button
        {
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(14, 8),
            HorizontalAlignment = HorizontalAlignment.Left,
            FontWeight = FontWeight.SemiBold
        };

        btn.Click += async (_, _) =>
        {
            if (btn.Tag is not (RenderContext curCtx, OpenUIComponent curNode)) return;
            if (curNode.Props.TryGetValue("action", out var actVal) && actVal is OpenUIActionList list)
            {
                await curCtx.Runtime.ExecuteActionsAsync(list.Actions, curCtx.CurrentFormName);
            }
            else if (!string.IsNullOrEmpty(curNode.StatementId))
            {
                await curCtx.Runtime.TriggerButtonAsync(curNode.StatementId!);
            }
        };

        return btn;
    }

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not Button btn) return;
        btn.Tag = (ctx, node);
        btn.Content = node.GetString("label", "Action");

        var variant = node.GetString("variant", "primary").ToLowerInvariant();
        if (variant is "secondary" or "outline" or "ghost")
        {
            btn.Background = ctx.Theme.SunkBackground;
            btn.Foreground = ctx.Theme.TextPrimary;
            btn.BorderBrush = ctx.Theme.BorderBrush;
            btn.BorderThickness = new Thickness(1);
        }
        else if (variant is "danger" or "destructive")
        {
            btn.Background = ctx.Theme.DangerBorder;
            btn.Foreground = ctx.Theme.AccentForeground;
            btn.BorderThickness = new Thickness(0);
        }
        else
        {
            btn.Background = ctx.Theme.Accent;
            btn.Foreground = ctx.Theme.AccentForeground;
            btn.BorderThickness = new Thickness(0);
        }
    }
}

internal sealed class FormAdapter : IComponentAdapter
{
    public string ComponentType => "Form";

    public Control Create(OpenUIComponent node, RenderContext ctx)
        => new StackPanel { Orientation = Orientation.Vertical, Spacing = 12 };

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not StackPanel panel) return;
        var formName = node.GetString("name", "form");
        ctx.ReconcilePanelChildren(panel, node.GetComponents("children"), AdapterHelpers.NodeKey(node, "form"), formNameOverride: formName);
    }
}

internal sealed class FormControlAdapter : IComponentAdapter
{
    public string ComponentType => "FormControl";

    public Control Create(OpenUIComponent node, RenderContext ctx)
    {
        var label = new TextBlock { FontSize = 12, FontWeight = FontWeight.SemiBold, IsVisible = false };
        var host = new StackPanel { Spacing = 6 };
        var hint = new TextBlock { FontSize = 11, IsVisible = false };
        return new StackPanel { Spacing = 4, Children = { label, host, hint } };
    }

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not StackPanel panel || panel.Children.Count < 3) return;
        if (panel.Children[0] is TextBlock lbl)
        {
            var l = node.GetString("label");
            lbl.Text = l;
            lbl.Foreground = ctx.Theme.TextSecondary;
            lbl.IsVisible = !string.IsNullOrWhiteSpace(l);
        }
        if (panel.Children[1] is StackPanel host)
        {
            ctx.ReconcilePanelChildren(host, node.GetComponents("children"), AdapterHelpers.NodeKey(node, "fc"));
        }
        if (panel.Children[2] is TextBlock hint)
        {
            var h = node.GetString("hint");
            hint.Text = h;
            hint.Foreground = ctx.Theme.TextMuted;
            hint.IsVisible = !string.IsNullOrWhiteSpace(h);
        }
    }
}

internal sealed class InputAdapter : IComponentAdapter
{
    public string ComponentType { get; }
    private readonly bool _multiline;

    public InputAdapter(string componentType = "Input", bool multiline = false)
    {
        ComponentType = componentType;
        _multiline = multiline;
    }

    public Control Create(OpenUIComponent node, RenderContext ctx)
    {
        var label = new TextBlock { FontSize = 12, FontWeight = FontWeight.Medium, IsVisible = false };
        var errText = new TextBlock { FontSize = 11, IsVisible = false };

        var tb = new TextBox
        {
            AcceptsReturn = _multiline,
            TextWrapping = _multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
            MinHeight = _multiline ? 84 : 34,
            CornerRadius = new CornerRadius(6)
        };

        var state = new TextBindingState
        {
            Runtime = ctx.Runtime,
            ErrorText = errText,
            DangerBrush = ctx.Theme.DangerText,
            ComponentType = ComponentType.ToLowerInvariant()
        };
        tb.Tag = state;

        tb.PropertyChanged += (_, e) =>
        {
            if (e.Property != TextBox.TextProperty || state.IsUpdating) return;
            state.HasUserEdited = true;
            var text = tb.Text ?? string.Empty;
            ValidationHelper.ApplyError(state, text);
            state.Runtime.SetFieldValue(
                state.StatementId,
                state.FormName,
                state.FieldName,
                state.ComponentType,
                state.BoundState,
                new OpenUIString(text));
        };

        return new StackPanel { Spacing = 4, Children = { label, tb, errText } };
    }

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not StackPanel panel || panel.Children.Count < 3) return;
        if (panel.Children[0] is not TextBlock lbl || panel.Children[1] is not TextBox tb || tb.Tag is not TextBindingState state)
            return;

        var fieldName = node.GetString("name");
        var labelText = node.GetString("label");
        lbl.Text = labelText;
        lbl.Foreground = ctx.Theme.TextSecondary;
        lbl.IsVisible = !string.IsNullOrWhiteSpace(labelText);

        tb.Watermark = node.GetString("placeholder");
        tb.Background = ctx.Theme.SunkBackground;
        tb.Foreground = ctx.Theme.TextPrimary;
        tb.BorderBrush = ctx.Theme.BorderBrush;

        state.Runtime = ctx.Runtime;
        state.StatementId = node.StatementId;
        state.FormName = ctx.CurrentFormName;
        state.FieldName = fieldName;
        state.DangerBrush = ctx.Theme.DangerText;
        state.Rules = node.Props.TryGetValue("rules", out var rv) ? rv as OpenUIObject : null;

        string incomingText;
        if (node.Props.TryGetValue("value", out var valProp) && valProp is OpenUIBinding binding)
        {
            state.BoundState = binding.StateName;
            incomingText = ctx.Runtime.GetStateValue(binding.StateName).ToDisplayString();
        }
        else
        {
            state.BoundState = null;
            var stored = !string.IsNullOrEmpty(fieldName)
                ? ctx.Runtime.GetFormFieldValue(ctx.CurrentFormName, fieldName)
                : null;
            incomingText = stored != null ? stored.ToDisplayString() : node.GetString("value");
        }

        if ((!state.HasUserEdited || !string.IsNullOrEmpty(state.BoundState)) && (tb.Text ?? string.Empty) != incomingText)
        {
            state.IsUpdating = true;
            try
            {
                tb.Text = incomingText;
            }
            finally
            {
                state.IsUpdating = false;
            }
        }

        ValidationHelper.ApplyError(state, tb.Text ?? string.Empty);
    }
}

internal sealed class SelectAdapter : IComponentAdapter
{
    public string ComponentType => "Select";

    private sealed class SelectState
    {
        public required OpenUIRuntime Runtime { get; set; }
        public string? StatementId { get; set; }
        public string? FormName { get; set; }
        public string FieldName { get; set; } = string.Empty;
        public string? BoundState { get; set; }
        public bool IsUpdating { get; set; }
        public List<(string Value, string Label)> Options { get; } = new();
    }

    public Control Create(OpenUIComponent node, RenderContext ctx)
    {
        var label = new TextBlock { FontSize = 12, FontWeight = FontWeight.Medium, IsVisible = false };
        var combo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, CornerRadius = new CornerRadius(6) };

        var state = new SelectState { Runtime = ctx.Runtime };
        combo.Tag = state;

        combo.SelectionChanged += (_, _) =>
        {
            if (state.IsUpdating) return;
            var idx = combo.SelectedIndex;
            if (idx < 0 || idx >= state.Options.Count) return;
            var val = state.Options[idx].Value;
            state.Runtime.SetFieldValue(
                state.StatementId,
                state.FormName,
                state.FieldName,
                "select",
                state.BoundState,
                new OpenUIString(val));
        };

        return new StackPanel { Spacing = 4, Children = { label, combo } };
    }

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not StackPanel panel || panel.Children.Count < 2) return;
        if (panel.Children[0] is not TextBlock lbl || panel.Children[1] is not ComboBox combo || combo.Tag is not SelectState state)
            return;

        var labelText = node.GetString("label");
        lbl.Text = labelText;
        lbl.Foreground = ctx.Theme.TextSecondary;
        lbl.IsVisible = !string.IsNullOrWhiteSpace(labelText);

        var fieldName = node.GetString("name");
        state.Runtime = ctx.Runtime;
        state.StatementId = node.StatementId;
        state.FormName = ctx.CurrentFormName;
        state.FieldName = fieldName;

        var newOpts = new List<(string Value, string Label)>();
        foreach (var opt in node.GetComponents("options"))
        {
            var v = opt.GetString("value");
            var l = opt.GetString("label", v);
            newOpts.Add((v, l));
        }

        state.IsUpdating = true;
        try
        {
            if (!state.Options.SequenceEqual(newOpts))
            {
                state.Options.Clear();
                state.Options.AddRange(newOpts);
                combo.ItemsSource = newOpts.Select(o => o.Label).ToList();
            }

            string currentVal;
            if (node.Props.TryGetValue("value", out var vp) && vp is OpenUIBinding b)
            {
                state.BoundState = b.StateName;
                currentVal = ctx.Runtime.GetStateValue(b.StateName).ToDisplayString();
            }
            else
            {
                state.BoundState = null;
                var stored = !string.IsNullOrEmpty(fieldName) ? ctx.Runtime.GetFormFieldValue(ctx.CurrentFormName, fieldName) : null;
                currentVal = stored != null ? stored.ToDisplayString() : node.GetString("value");
            }

            var matchIdx = state.Options.FindIndex(o => o.Value == currentVal || o.Label == currentVal);
            if (matchIdx >= 0 && combo.SelectedIndex != matchIdx)
            {
                combo.SelectedIndex = matchIdx;
            }
        }
        finally
        {
            state.IsUpdating = false;
        }
    }
}

internal sealed class SelectItemAdapter : IComponentAdapter
{
    public string ComponentType => "SelectItem";
    public Control Create(OpenUIComponent node, RenderContext ctx) => new Border { IsVisible = false };
    public void Update(Control control, OpenUIComponent node, RenderContext ctx) { }
}

internal sealed class CheckboxAdapter : IComponentAdapter
{
    public string ComponentType { get; }
    private readonly bool _isToggle;

    private sealed class BoolState
    {
        public required OpenUIRuntime Runtime { get; set; }
        public string? StatementId { get; set; }
        public string? FormName { get; set; }
        public string FieldName { get; set; } = string.Empty;
        public string? BoundState { get; set; }
        public bool IsUpdating { get; set; }
    }

    public CheckboxAdapter(string componentType = "Checkbox", bool isToggle = false)
    {
        ComponentType = componentType;
        _isToggle = isToggle;
    }

    public Control Create(OpenUIComponent node, RenderContext ctx)
    {
        Control ctrl = _isToggle ? new ToggleSwitch() : new CheckBox();
        var state = new BoolState { Runtime = ctx.Runtime };
        ctrl.Tag = state;

        if (ctrl is ToggleSwitch ts)
        {
            ts.IsCheckedChanged += (_, _) => OnChanged(state, ts.IsChecked == true);
        }
        else if (ctrl is CheckBox cb)
        {
            cb.IsCheckedChanged += (_, _) => OnChanged(state, cb.IsChecked == true);
        }
        return ctrl;
    }

    private void OnChanged(BoolState state, bool val)
    {
        if (state.IsUpdating) return;
        state.Runtime.SetFieldValue(
            state.StatementId,
            state.FormName,
            state.FieldName,
            ComponentType.ToLowerInvariant(),
            state.BoundState,
            OpenUIBool.From(val));
    }

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control.Tag is not BoolState state) return;
        var fieldName = node.GetString("name");
        state.Runtime = ctx.Runtime;
        state.StatementId = node.StatementId;
        state.FormName = ctx.CurrentFormName;
        state.FieldName = fieldName;

        bool isChecked;
        if (node.Props.TryGetValue("checked", out var cp) && cp is OpenUIBinding b)
        {
            state.BoundState = b.StateName;
            isChecked = ctx.Runtime.GetStateValue(b.StateName).ToBoolean();
        }
        else
        {
            state.BoundState = null;
            var stored = !string.IsNullOrEmpty(fieldName) ? ctx.Runtime.GetFormFieldValue(ctx.CurrentFormName, fieldName) : null;
            isChecked = stored != null ? stored.ToBoolean() : node.GetBool("checked");
        }

        var label = node.GetString("label");
        state.IsUpdating = true;
        try
        {
            if (control is ToggleSwitch ts)
            {
                ts.OnContent = label;
                ts.OffContent = label;
                ts.Foreground = ctx.Theme.TextPrimary;
                ts.IsChecked = isChecked;
            }
            else if (control is CheckBox cb)
            {
                cb.Content = label;
                cb.Foreground = ctx.Theme.TextPrimary;
                cb.IsChecked = isChecked;
            }
        }
        finally
        {
            state.IsUpdating = false;
        }
    }
}
