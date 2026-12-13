using OpenUI.Avalonia.Adapters;
using OpenUI.Avalonia.Controls;
using OpenUI.Avalonia.Reconciler;
using OpenUI.Lang.Schema;
using OpenUI.Lang.Values;

namespace OpenUI.Avalonia.Library;

public static class StandardAvaloniaLibrary
{
    public static LibrarySpec CreateSpec()
    {
        return new LibraryBuilder("openui-avalonia-standard", "1.0.0")
            .WithRoot("Stack")
            // Layout & Surface
            .Component("Stack", c => c
                .Prop("children", PropKind.ComponentArray, required: true)
                .Prop("direction", PropKind.String, enumValues: new[] { "column", "row", "vertical", "horizontal" }, defaultValue: new OpenUIString("column"))
                .Prop("gap", PropKind.String, enumValues: new[] { "none", "xs", "s", "m", "l", "xl" }, defaultValue: new OpenUIString("m"))
                .Prop("align", PropKind.String, enumValues: new[] { "start", "center", "end", "stretch" }))
            .Component("Card", c => c
                .Prop("children", PropKind.ComponentArray, required: true)
                .Prop("variant", PropKind.String, enumValues: new[] { "card", "sunk", "default", "elevated", "outlined", "flat" }, defaultValue: new OpenUIString("card")))
            .Component("CardHeader", c => c
                .Prop("title", PropKind.String, required: true)
                .Prop("subtitle", PropKind.String))
            .Component("Header", c => c
                .Prop("title", PropKind.String, required: true)
                .Prop("subtitle", PropKind.String)
                .Prop("level", PropKind.Number, defaultValue: new OpenUINumber(2)))
            .Component("Divider", _ => { })
            .Component("Tabs", c => c
                .Prop("items", PropKind.ComponentArray, required: true))
            .Component("TabItem", c => c
                .Prop("value", PropKind.String, required: true)
                .Prop("label", PropKind.String, required: true)
                .Prop("children", PropKind.ComponentArray, required: true))
            .Component("List", c => c
                .Prop("items", PropKind.Array, required: true))

            // Typography & Display
            .Component("Text", c => c
                .Prop("text", PropKind.String, required: true)
                .Prop("size", PropKind.String, enumValues: new[] { "xs", "sm", "small", "m", "md", "base", "body", "lg", "large", "xl", "h1", "h2", "h3", "caption" })
                .Prop("weight", PropKind.String, enumValues: new[] { "normal", "regular", "medium", "semibold", "bold" })
                .Prop("tone", PropKind.String, enumValues: new[] { "default", "primary", "secondary", "muted", "success", "warning", "danger", "error", "info", "accent" }))
            .Component("Metric", c => c
                .Prop("label", PropKind.String, required: true)
                .Prop("value", PropKind.Any, required: true)
                .Prop("delta", PropKind.String)
                .Prop("trend", PropKind.String, enumValues: new[] { "up", "down", "neutral" }))
            .Component("Stat", c => c
                .Prop("label", PropKind.String, required: true)
                .Prop("value", PropKind.Any, required: true)
                .Prop("delta", PropKind.String)
                .Prop("trend", PropKind.String, enumValues: new[] { "up", "down", "neutral" }))
            .Component("Tag", c => c
                .Prop("text", PropKind.String, required: true)
                .Prop("variant", PropKind.String, enumValues: new[] { "default", "neutral", "info", "success", "warning", "danger", "error", "accent" }))
            .Component("Badge", c => c
                .Prop("text", PropKind.String, required: true)
                .Prop("variant", PropKind.String, enumValues: new[] { "default", "neutral", "info", "success", "warning", "danger", "error", "accent" }))
            .Component("Callout", c => c
                .Prop("variant", PropKind.String, required: true, enumValues: new[] { "info", "success", "warning", "danger", "error", "neutral" })
                .Prop("title", PropKind.String, required: true)
                .Prop("description", PropKind.String))
            .Component("ProgressBar", c => c
                .Prop("value", PropKind.Number, required: true)
                .Prop("max", PropKind.Number, defaultValue: new OpenUINumber(100))
                .Prop("label", PropKind.String))
            .Component("Progress", c => c
                .Prop("value", PropKind.Number, required: true)
                .Prop("max", PropKind.Number, defaultValue: new OpenUINumber(100))
                .Prop("label", PropKind.String))
            .Component("CodeBlock", c => c
                .Prop("code", PropKind.String, required: true)
                .Prop("language", PropKind.String))
            .Component("Image", c => c
                .Prop("src", PropKind.String, required: true)
                .Prop("alt", PropKind.String)
                .Prop("height", PropKind.Number))
            .Component("Table", c => c
                .Prop("columns", PropKind.ComponentArray, required: true)
                .Prop("rows", PropKind.Array, required: true))
            .Component("Col", c => c
                .Prop("label", PropKind.String, required: true)
                .Prop("key", PropKind.String))

            // Interactive & Forms
            .Component("Button", c => c
                .Prop("label", PropKind.String, required: true)
                .Prop("action", PropKind.Action)
                .Prop("variant", PropKind.String, enumValues: new[] { "primary", "secondary", "outline", "ghost", "danger", "default" }, defaultValue: new OpenUIString("primary")))
            .Component("Form", c => c
                .Prop("name", PropKind.String, required: true)
                .Prop("children", PropKind.ComponentArray, required: true)
                .Prop("buttons", PropKind.Component))
            .Component("FormControl", c => c
                .Prop("label", PropKind.String, required: true)
                .Prop("children", PropKind.ComponentArray, required: true)
                .Prop("hint", PropKind.String))
            .Component("Input", c => c
                .Prop("name", PropKind.String, required: true)
                .Prop("placeholder", PropKind.String)
                .Prop("type", PropKind.String)
                .Prop("rules", PropKind.Object)
                .Prop("value", PropKind.String, bindable: true)
                .Prop("label", PropKind.String))
            .Component("TextArea", c => c
                .Prop("name", PropKind.String, required: true)
                .Prop("placeholder", PropKind.String)
                .Prop("rules", PropKind.Object)
                .Prop("value", PropKind.String, bindable: true)
                .Prop("label", PropKind.String))
            .Component("Select", c => c
                .Prop("name", PropKind.String, required: true)
                .Prop("options", PropKind.ComponentArray, required: true)
                .Prop("placeholder", PropKind.String)
                .Prop("rules", PropKind.Object)
                .Prop("value", PropKind.String, bindable: true)
                .Prop("label", PropKind.String))
            .Component("SelectItem", c => c
                .Prop("value", PropKind.String, required: true)
                .Prop("label", PropKind.String, required: true))
            .Component("Checkbox", c => c
                .Prop("name", PropKind.String, required: true)
                .Prop("label", PropKind.String, required: true)
                .Prop("checked", PropKind.Boolean, bindable: true))
            .Component("Toggle", c => c
                .Prop("name", PropKind.String, required: true)
                .Prop("label", PropKind.String, required: true)
                .Prop("checked", PropKind.Boolean, bindable: true))

            // Data Visualization (Skia DrawingContext)
            .Component("Series", c => c
                .Prop("category", PropKind.String, required: true)
                .Prop("values", PropKind.Array, required: true))
            .Component("BarChart", c => c
                .Prop("labels", PropKind.Array, required: true)
                .Prop("series", PropKind.Array, required: true)
                .Prop("title", PropKind.String))
            .Component("LineChart", c => c
                .Prop("labels", PropKind.Array, required: true)
                .Prop("series", PropKind.Array, required: true)
                .Prop("title", PropKind.String))
            .Component("AreaChart", c => c
                .Prop("labels", PropKind.Array, required: true)
                .Prop("series", PropKind.Array, required: true)
                .Prop("title", PropKind.String))
            .Component("PieChart", c => c
                .Prop("labels", PropKind.Array, required: true)
                .Prop("values", PropKind.Array, required: true)
                .Prop("title", PropKind.String))
            .Build();
    }

    public static AvaloniaComponentRegistry CreateRegistry()
    {
        return new AvaloniaComponentRegistry()
            .Register(new StackAdapter())
            .Register(new CardAdapter())
            .Register(new CardHeaderAdapter())
            .Register(new HeaderAdapter())
            .Register(new DividerAdapter())
            .Register(new TabsAdapter())
            .Register(new TabItemAdapter())
            .Register(new ListAdapter())
            .Register(new TextAdapter())
            .Register(new MetricAdapter("Metric"))
            .Register(new MetricAdapter("Stat"))
            .Register(new TagAdapter("Tag"))
            .Register(new TagAdapter("Badge"))
            .Register(new CalloutAdapter())
            .Register(new ProgressBarAdapter("ProgressBar"))
            .Register(new ProgressBarAdapter("Progress"))
            .Register(new CodeBlockAdapter())
            .Register(new ImageAdapter())
            .Register(new TableAdapter())
            .Register(new ColAdapter())
            .Register(new ButtonAdapter())
            .Register(new FormAdapter())
            .Register(new FormControlAdapter())
            .Register(new InputAdapter("Input", multiline: false))
            .Register(new InputAdapter("TextArea", multiline: true))
            .Register(new SelectAdapter())
            .Register(new SelectItemAdapter())
            .Register(new CheckboxAdapter("Checkbox", isToggle: false))
            .Register(new CheckboxAdapter("Toggle", isToggle: true))
            .Register(new SeriesAdapter())
            .Register(new ChartAdapter<SkiaBarChart>("BarChart"))
            .Register(new ChartAdapter<SkiaLineChart>("LineChart"))
            .Register(new ChartAdapter<SkiaAreaChart>("AreaChart"))
            .Register(new ChartAdapter<SkiaPieChart>("PieChart"));
    }
}
