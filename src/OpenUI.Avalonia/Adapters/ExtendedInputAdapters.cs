using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using OpenUI.Avalonia.Reconciler;
using OpenUI.Lang.Runtime;
using OpenUI.Lang.Values;

namespace OpenUI.Avalonia.Adapters;

internal sealed class FieldBindingState
{
    public required OpenUIRuntime Runtime { get; set; }
    public string? StatementId { get; set; }
    public string? FormName { get; set; }
    public string FieldName { get; set; } = string.Empty;
    public string? BoundState { get; set; }
    public string ItemValue { get; set; } = string.Empty;
    public bool IsUpdating { get; set; }
}

internal sealed class SliderAdapter : IComponentAdapter
{
    public string ComponentType => "Slider";

    private sealed class SliderState
    {
        public required OpenUIRuntime Runtime { get; set; }
        public string? StatementId { get; set; }
        public string? FormName { get; set; }
        public string FieldName { get; set; } = string.Empty;
        public string? BoundState { get; set; }
        public bool IsUpdating { get; set; }
        public bool HasUserEdited { get; set; }
        public required TextBlock LabelText { get; init; }
        public required TextBlock ValueText { get; init; }
        public required Slider Slider { get; init; }
    }

    public Control Create(OpenUIComponent node, RenderContext ctx)
    {
        var label = new TextBlock { FontSize = 12.5, FontWeight = FontWeight.Medium, IsVisible = false };
        var valText = new TextBlock { FontSize = 12, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Right };
        var topRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(label, 0);
        Grid.SetColumn(valText, 1);
        topRow.Children.Add(label);
        topRow.Children.Add(valText);

        var slider = new Slider { Minimum = 0, Maximum = 100, TickFrequency = 1 };
        var wrapper = new StackPanel { Spacing = 4, Children = { topRow, slider } };

        var state = new SliderState
        {
            Runtime = ctx.Runtime,
            LabelText = label,
            ValueText = valText,
            Slider = slider
        };
        wrapper.Tag = state;

        slider.PropertyChanged += (_, e) =>
        {
            if (e.Property != Slider.ValueProperty || state.IsUpdating) return;
            state.HasUserEdited = true;
            var cur = slider.Value;
            state.ValueText.Text = FormatNum(cur);
            state.Runtime.SetFieldValue(
                state.StatementId,
                state.FormName,
                state.FieldName,
                "slider",
                state.BoundState,
                new OpenUINumber(cur));
        };

        return wrapper;
    }

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not StackPanel wrapper || wrapper.Tag is not SliderState state) return;
        state.Runtime = ctx.Runtime;
        state.StatementId = node.StatementId;
        state.FormName = ctx.CurrentFormName;
        state.FieldName = node.GetString("name");

        var labelStr = node.GetString("label");
        state.LabelText.Text = labelStr;
        state.LabelText.Foreground = ctx.Theme.TextSecondary;
        state.LabelText.IsVisible = !string.IsNullOrWhiteSpace(labelStr);
        state.ValueText.Foreground = ctx.Theme.TextPrimary;
        AutomationProperties.SetName(state.Slider, string.IsNullOrWhiteSpace(labelStr) ? (string.IsNullOrWhiteSpace(state.FieldName) ? "Slider" : state.FieldName) : labelStr);

        double? target = null;
        if (node.Props.TryGetValue("value", out var vp) && vp is OpenUIBinding binding)
        {
            state.BoundState = binding.StateName;
            var sv = ctx.Runtime.GetStateValue(binding.StateName);
            if (sv is OpenUINumber sn) target = sn.Value;
        }
        else
        {
            state.BoundState = null;
            if (!state.HasUserEdited)
            {
                var stored = !string.IsNullOrEmpty(state.FieldName) ? ctx.Runtime.GetFormFieldValue(ctx.CurrentFormName, state.FieldName) : null;
                target = stored is OpenUINumber sn ? sn.Value : node.GetNumber("value") ?? node.GetNumber("defaultValue");
            }
        }

        var min = node.GetNumber("min") ?? 0;
        var max = node.GetNumber("max") ?? 100;
        var step = node.GetNumber("step") ?? 1;
        state.IsUpdating = true;
        try
        {
            state.Slider.Minimum = min;
            state.Slider.Maximum = Math.Max(min + 0.01, max);
            state.Slider.TickFrequency = Math.Max(0.01, step);

            if (target.HasValue)
            {
                state.Slider.Value = Math.Clamp(target.Value, state.Slider.Minimum, state.Slider.Maximum);
            }
            else if (!state.HasUserEdited)
            {
                state.Slider.Value = min;
            }
            state.ValueText.Text = FormatNum(state.Slider.Value);
        }
        finally
        {
            state.IsUpdating = false;
        }
    }

    private static string FormatNum(double v) => Math.Abs(v % 1) < 1e-6 ? ((long)Math.Round(v)).ToString() : v.ToString("0.##");
}

internal sealed class RadioGroupAdapter : IComponentAdapter
{
    public string ComponentType => "RadioGroup";

    public Control Create(OpenUIComponent node, RenderContext ctx)
        => new StackPanel { Orientation = Orientation.Vertical, Spacing = 6 };

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not StackPanel panel) return;
        var name = node.GetString("name", "radio");

        string? boundState = null;
        string selectedValue;
        if (node.Props.TryGetValue("value", out var vp) && vp is OpenUIBinding binding)
        {
            boundState = binding.StateName;
            selectedValue = ctx.Runtime.GetStateValue(binding.StateName).ToDisplayString();
        }
        else
        {
            var stored = !string.IsNullOrEmpty(name) ? ctx.Runtime.GetFormFieldValue(ctx.CurrentFormName, name) : null;
            selectedValue = stored != null ? stored.ToDisplayString() : node.GetString("value", node.GetString("defaultValue"));
        }

        var items = node.GetComponents("items").ToList();
        var groupKey = $"{node.StatementId ?? name}:{ctx.CurrentPath}";

        while (panel.Children.Count > items.Count)
            panel.Children.RemoveAt(panel.Children.Count - 1);

        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var val = item.GetString("value", item.GetString("label", i.ToString()));
            var lbl = item.GetString("label", val);
            var desc = item.GetString("description");
            var display = string.IsNullOrWhiteSpace(desc) ? lbl : $"{lbl} — {desc}";

            RadioButton rb;
            FieldBindingState state;
            if (i < panel.Children.Count && panel.Children[i] is RadioButton existing && existing.Tag is FieldBindingState existingState)
            {
                rb = existing;
                state = existingState;
            }
            else
            {
                state = new FieldBindingState { Runtime = ctx.Runtime };
                rb = new RadioButton { GroupName = groupKey, FontSize = 13, Tag = state };
                rb.IsCheckedChanged += (_, _) =>
                {
                    if (rb.IsChecked != true || state.IsUpdating) return;
                    state.Runtime.SetFieldValue(state.StatementId, state.FormName, state.FieldName, "radiogroup", state.BoundState, new OpenUIString(state.ItemValue));
                };
                panel.Children.Add(rb);
            }

            state.Runtime = ctx.Runtime;
            state.StatementId = node.StatementId;
            state.FormName = ctx.CurrentFormName;
            state.FieldName = name;
            state.BoundState = boundState;
            state.ItemValue = val;
            state.IsUpdating = true;
            try
            {
                rb.GroupName = groupKey;
                rb.Content = display;
                rb.Foreground = ctx.Theme.TextPrimary;
                AutomationProperties.SetName(rb, display);
                rb.IsChecked = string.Equals(selectedValue, val, StringComparison.Ordinal);
            }
            finally
            {
                state.IsUpdating = false;
            }
        }
    }
}

internal sealed class RadioItemAdapter : IComponentAdapter
{
    public string ComponentType => "RadioItem";
    public Control Create(OpenUIComponent node, RenderContext ctx) => new Border { IsVisible = false };
    public void Update(Control control, OpenUIComponent node, RenderContext ctx) { }
}

internal sealed class CheckBoxGroupAdapter : IComponentAdapter
{
    public string ComponentType => "CheckBoxGroup";

    public Control Create(OpenUIComponent node, RenderContext ctx)
        => new StackPanel { Orientation = Orientation.Vertical, Spacing = 6 };

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not StackPanel panel) return;
        ctx.ReconcilePanelChildren(panel, node.GetComponents("items"), ctx.CurrentPath);
    }
}

internal sealed class CheckBoxItemAdapter : IComponentAdapter
{
    public string ComponentType => "CheckBoxItem";

    public Control Create(OpenUIComponent node, RenderContext ctx)
    {
        var state = new FieldBindingState { Runtime = ctx.Runtime };
        var cb = new CheckBox { FontSize = 13, Tag = state };
        cb.IsCheckedChanged += (_, _) =>
        {
            if (state.IsUpdating) return;
            state.Runtime.SetFieldValue(state.StatementId, state.FormName, state.FieldName, "checkbox", state.BoundState, OpenUIBool.From(cb.IsChecked == true));
        };
        return cb;
    }

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not CheckBox cb || cb.Tag is not FieldBindingState state) return;
        var field = node.GetString("name");
        var label = node.GetString("label");
        var desc = node.GetString("description");
        cb.Content = string.IsNullOrWhiteSpace(desc) ? label : $"{label} — {desc}";
        cb.Foreground = ctx.Theme.TextPrimary;
        AutomationProperties.SetName(cb, label);

        string? boundState = null;
        bool val;
        if (node.Props.TryGetValue("checked", out var cp) && cp is OpenUIBinding binding)
        {
            boundState = binding.StateName;
            val = ctx.Runtime.GetStateValue(binding.StateName).ToBoolean();
        }
        else
        {
            var stored = !string.IsNullOrEmpty(field) ? ctx.Runtime.GetFormFieldValue(ctx.CurrentFormName, field) : null;
            val = stored != null ? stored.ToBoolean() : node.GetBool("checked", node.GetBool("defaultChecked", false));
        }

        state.Runtime = ctx.Runtime;
        state.StatementId = node.StatementId;
        state.FormName = ctx.CurrentFormName;
        state.FieldName = field;
        state.BoundState = boundState;
        state.IsUpdating = true;
        try { cb.IsChecked = val; }
        finally { state.IsUpdating = false; }
    }
}

internal sealed class SwitchGroupAdapter : IComponentAdapter
{
    public string ComponentType => "SwitchGroup";

    public Control Create(OpenUIComponent node, RenderContext ctx)
        => new StackPanel { Orientation = Orientation.Vertical, Spacing = 8 };

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not StackPanel panel) return;
        ctx.ReconcilePanelChildren(panel, node.GetComponents("items"), ctx.CurrentPath);
    }
}

internal sealed class SwitchItemAdapter : IComponentAdapter
{
    public string ComponentType => "SwitchItem";

    public Control Create(OpenUIComponent node, RenderContext ctx)
    {
        var state = new FieldBindingState { Runtime = ctx.Runtime };
        var sw = new ToggleSwitch { FontSize = 13, Tag = state };
        sw.IsCheckedChanged += (_, _) =>
        {
            if (state.IsUpdating) return;
            state.Runtime.SetFieldValue(state.StatementId, state.FormName, state.FieldName, "toggle", state.BoundState, OpenUIBool.From(sw.IsChecked == true));
        };
        return sw;
    }

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not ToggleSwitch sw || sw.Tag is not FieldBindingState state) return;
        var field = node.GetString("name");
        var label = node.GetString("label");
        var desc = node.GetString("description");
        var text = string.IsNullOrWhiteSpace(desc) ? label : $"{label} — {desc}";
        sw.OnContent = text;
        sw.OffContent = text;
        sw.Foreground = ctx.Theme.TextPrimary;
        AutomationProperties.SetName(sw, label);

        string? boundState = null;
        bool val;
        if (node.Props.TryGetValue("checked", out var cp) && cp is OpenUIBinding binding)
        {
            boundState = binding.StateName;
            val = ctx.Runtime.GetStateValue(binding.StateName).ToBoolean();
        }
        else
        {
            var stored = !string.IsNullOrEmpty(field) ? ctx.Runtime.GetFormFieldValue(ctx.CurrentFormName, field) : null;
            val = stored != null ? stored.ToBoolean() : node.GetBool("checked", node.GetBool("defaultChecked", false));
        }

        state.Runtime = ctx.Runtime;
        state.StatementId = node.StatementId;
        state.FormName = ctx.CurrentFormName;
        state.FieldName = field;
        state.BoundState = boundState;
        state.IsUpdating = true;
        try { sw.IsChecked = val; }
        finally { state.IsUpdating = false; }
    }
}

internal sealed class DatePickerAdapter : IComponentAdapter
{
    public string ComponentType => "DatePicker";

    public Control Create(OpenUIComponent node, RenderContext ctx)
    {
        var label = new TextBlock { FontSize = 12.5, FontWeight = FontWeight.Medium, IsVisible = false };
        var state = new FieldBindingState { Runtime = ctx.Runtime };
        var picker = new CalendarDatePicker { HorizontalAlignment = HorizontalAlignment.Stretch, Tag = state };
        var stack = new StackPanel { Spacing = 4, Children = { label, picker } };

        picker.SelectedDateChanged += (_, _) =>
        {
            if (state.IsUpdating) return;
            var iso = picker.SelectedDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty;
            state.Runtime.SetFieldValue(state.StatementId, state.FormName, state.FieldName, "datepicker", state.BoundState, new OpenUIString(iso));
        };

        return stack;
    }

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not StackPanel stack || stack.Children.Count < 2) return;
        if (stack.Children[0] is TextBlock lbl)
        {
            var lStr = node.GetString("label");
            lbl.Text = lStr;
            lbl.Foreground = ctx.Theme.TextSecondary;
            lbl.IsVisible = !string.IsNullOrWhiteSpace(lStr);
        }

        if (stack.Children[1] is not CalendarDatePicker picker || picker.Tag is not FieldBindingState state) return;
        var field = node.GetString("name");
        picker.Watermark = node.GetString("placeholder", "Select date...");
        var accName = node.GetString("label");
        AutomationProperties.SetName(picker, string.IsNullOrWhiteSpace(accName) ? (string.IsNullOrWhiteSpace(field) ? "Date" : field) : accName);

        string? boundState = null;
        string rawDate;
        if (node.Props.TryGetValue("value", out var vp) && vp is OpenUIBinding binding)
        {
            boundState = binding.StateName;
            rawDate = ctx.Runtime.GetStateValue(binding.StateName).ToDisplayString();
        }
        else
        {
            var stored = !string.IsNullOrEmpty(field) ? ctx.Runtime.GetFormFieldValue(ctx.CurrentFormName, field) : null;
            rawDate = stored != null ? stored.ToDisplayString() : node.GetString("value");
        }

        state.Runtime = ctx.Runtime;
        state.StatementId = node.StatementId;
        state.FormName = ctx.CurrentFormName;
        state.FieldName = field;
        state.BoundState = boundState;
        state.IsUpdating = true;
        try
        {
            if (DateTime.TryParse(rawDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
                picker.SelectedDate = dt;
            else if (string.IsNullOrWhiteSpace(rawDate))
                picker.SelectedDate = null;
        }
        finally
        {
            state.IsUpdating = false;
        }
    }
}
