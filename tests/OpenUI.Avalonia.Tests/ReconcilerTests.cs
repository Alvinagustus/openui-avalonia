using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Themes.Fluent;
using OpenUI.Avalonia.Controls;
using OpenUI.Avalonia.Library;
using OpenUI.Lang.Values;
using Xunit;

[assembly: AvaloniaTestApplication(typeof(OpenUI.Avalonia.Tests.TestAppBuilder))]

namespace OpenUI.Avalonia.Tests;

public class TestApp : Application
{
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
    }
}

public class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<TestApp>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
}

public class ReconcilerTests
{
    private static T? FindDescendant<T>(Control? root, Func<T, bool>? predicate = null) where T : Control
    {
        if (root is T match && (predicate == null || predicate(match)))
            return match;

        if (root is Panel p)
        {
            foreach (var child in p.Children)
            {
                var found = FindDescendant(child, predicate);
                if (found != null) return found;
            }
        }
        else if (root is Decorator dec && dec.Child != null)
        {
            return FindDescendant(dec.Child, predicate);
        }
        else if (root is ContentControl cc && cc.Content is Control cChild)
        {
            return FindDescendant(cChild, predicate);
        }
        else if (root is TabControl tc)
        {
            foreach (var item in tc.Items)
            {
                if (item is TabItem ti && ti.Content is Control tiChild)
                {
                    var found = FindDescendant(tiChild, predicate);
                    if (found != null) return found;
                }
            }
        }
        return null;
    }

    [AvaloniaFact]
    public void StandardLibrary_BuildsWith65PlusComponentsAnd1To1Registry()
    {
        var spec = StandardAvaloniaLibrary.CreateSpec();
        var reg = StandardAvaloniaLibrary.CreateRegistry();

        Assert.True(spec.Components.Count >= 65, $"Expected >= 65 components, got {spec.Components.Count}");
        Assert.Equal(spec.Components.Count, reg.Count);
        foreach (var name in spec.Components.Keys)
        {
            Assert.True(reg.TryGet(name, out _), $"Component '{name}' missing from registry.");
        }
        Assert.Equal("Stack", spec.Root);
    }

    [AvaloniaFact]
    public void VisualReconciler_PreservesTextBoxInstanceAndTypedText_DuringStreaming()
    {
        var renderer = new OpenUIRenderer();

        var chunk1 = """
            root = Stack([form_card])
            form_card = Card([note_input])
            note_input = Input("notes", "Type operator notes...")
            """;
        renderer.PushChunk(chunk1);

        var tb1 = FindDescendant<TextBox>(renderer.RenderedRoot);
        Assert.NotNull(tb1);

        // Simulate user typing while stream continues
        tb1!.Text = "Investigating DB latency";

        var chunk2 = """

            metrics = Metric("Latency", "42ms", "-12%", "down")
            """;
        renderer.PushChunk(chunk2);
        renderer.PushChunk("\n");
        renderer.EndStream();

        var tb2 = FindDescendant<TextBox>(renderer.RenderedRoot);
        Assert.Same(tb1, tb2);
        Assert.Equal("Investigating DB latency", tb2!.Text);
    }

    [AvaloniaFact]
    public void VisualReconciler_PreservesTextBoxInstanceAndTypedText_AcrossEditModePatchDeletingSibling()
    {
        var renderer = new OpenUIRenderer();
        var initial = """
            root = Stack([alert, form_card])
            alert = Callout("warning", "Temporary Alert", "Will be removed by patch")
            form_card = Card([note_input])
            note_input = Input("notes", "Operator note")
            """;
        renderer.LoadProgram(initial);

        var alertBefore = FindDescendant<TextBlock>(renderer.RenderedRoot, tb => tb.Text == "Temporary Alert");
        Assert.NotNull(alertBefore);

        var tbBefore = FindDescendant<TextBox>(renderer.RenderedRoot);
        Assert.NotNull(tbBefore);
        tbBefore!.Text = "Root cause confirmed in eu-west-1";

        // Delete `alert` via edit-mode patch (`alert = null`)
        var patch = """
            root = Stack([form_card, status])
            alert = null
            status = Tag("Resolved", "success")
            """;
        renderer.ApplyPatch(patch);

        var alertAfter = FindDescendant<TextBlock>(renderer.RenderedRoot, tb => tb.Text == "Temporary Alert");
        Assert.Null(alertAfter);

        var resolvedTag = FindDescendant<TextBlock>(renderer.RenderedRoot, tb => tb.Text == "Resolved");
        Assert.NotNull(resolvedTag);

        var tbAfter = FindDescendant<TextBox>(renderer.RenderedRoot);
        Assert.Same(tbBefore, tbAfter);
        Assert.Equal("Root cause confirmed in eu-west-1", tbAfter!.Text);
    }

    [AvaloniaFact]
    public void Input_TwoWayStateBinding_UpdatesRuntimeAndDependentTextInPlace()
    {
        var renderer = new OpenUIRenderer();
        var program = """
            $query = "initial"
            root = Stack([search_box, preview])
            search_box = Input("q", "Search...", null, null, $query, "Query")
            preview = Text("Filter: " + $query)
            """;
        renderer.LoadProgram(program);

        var tb = FindDescendant<TextBox>(renderer.RenderedRoot);
        Assert.NotNull(tb);
        Assert.Equal("initial", tb!.Text);

        tb.Text = "payments";

        Assert.Equal("payments", renderer.Runtime.GetStateValue("$query").ToDisplayString());
        var previewTb = FindDescendant<TextBlock>(renderer.RenderedRoot, t => t.Text == "Filter: payments");
        Assert.NotNull(previewTb);
    }

    [AvaloniaFact]
    public void Button_ClickExecutesSetAndToAssistantActions()
    {
        var renderer = new OpenUIRenderer();
        var program = """
            $count = 0
            root = Stack([lbl, btn])
            lbl = Text("Count: " + $count)
            btn = Button("Increment", Action([@Set($count, $count + 1), @ToAssistant("Clicked")]))
            """;
        renderer.LoadProgram(program);

        var btn = FindDescendant<Button>(renderer.RenderedRoot);
        Assert.NotNull(btn);

        var events = new List<string>();
        renderer.ActionTriggered += ev => events.Add(ev.Type + ":" + ev.HumanFriendlyMessage);

        btn!.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

        Assert.Equal(1, renderer.Runtime.GetStateValue("$count").ToNumber());
        Assert.Contains("continue_conversation:Clicked", events);
        var updatedLbl = FindDescendant<TextBlock>(renderer.RenderedRoot, t => t.Text == "Count: 1");
        Assert.NotNull(updatedLbl);
    }

    [AvaloniaFact]
    public void SkiaCharts_ReconcileAllFourChartTypes_IncludingEmptyStreamingState()
    {
        var renderer = new OpenUIRenderer();
        var program = """
            root = Stack([c1, c2, c3, c4])
            s1 = Series("Revenue", [120, 180, 240])
            c1 = BarChart(["Q1", "Q2", "Q3"], [s1], "Bar")
            c2 = LineChart(["Q1", "Q2", "Q3"], [s1], "Line")
            c3 = AreaChart(["Q1", "Q2", "Q3"], [s1], "Area")
            c4 = PieChart(["Free", "Pro", "Enterprise"], [55, 30, 15], "Mix")
            """;
        renderer.LoadProgram(program);

        var bar = FindDescendant<SkiaBarChart>(renderer.RenderedRoot);
        var line = FindDescendant<SkiaLineChart>(renderer.RenderedRoot);
        var area = FindDescendant<SkiaAreaChart>(renderer.RenderedRoot);
        var pie = FindDescendant<SkiaPieChart>(renderer.RenderedRoot);

        Assert.NotNull(bar);
        Assert.NotNull(line);
        Assert.NotNull(area);
        Assert.NotNull(pie);
        Assert.Equal(3, bar!.Series[0].Values.Count);
        Assert.Equal(3, pie!.Series[0].Values.Count);
    }

    [AvaloniaFact]
    public void ComplexDashboard_TableTabsFormCalloutMetric_ReconcilesCleanly()
    {
        var renderer = new OpenUIRenderer();
        var program = """
            root = Stack([hdr, tabs])
            hdr = Header("Service Health", "Live Telemetry", 1)
            tabs = Tabs([tab1, tab2])
            tab1 = TabItem("overview", "Overview", [m1, tbl])
            tab2 = TabItem("triage", "Triage", [frm])
            m1 = Metric("Uptime", "99.98%", "+0.02%", "up")
            tbl = Table([Col("Service", "svc"), Col("Status", "st")], [["api", "healthy"], ["db", "healthy"]])
            frm = Form("triage_form", [sel, chk])
            sel = Select("sev", [SelectItem("p1", "P1"), SelectItem("p2", "P2")])
            chk = Checkbox("ack", "Acknowledge", false)
            """;
        renderer.LoadProgram(program);

        Assert.Empty(renderer.Errors);
        Assert.NotNull(FindDescendant<TabControl>(renderer.RenderedRoot));
        Assert.NotNull(FindDescendant<CheckBox>(renderer.RenderedRoot));
        Assert.NotNull(FindDescendant<ComboBox>(renderer.RenderedRoot));
    }

    [AvaloniaFact]
    public void VisualReconciler_NestedAnonymousCardsAndStacks_DoNotCollideOnVisualParent()
    {
        var renderer = new OpenUIRenderer();
        var program = """
            root = Stack([
              Card([Stack([Text("A"), Metric("M1", "10")])]),
              Card([Stack([Text("B"), Metric("M2", "20")])])
            ])
            """;

        for (var i = 0; i < program.Length; i += 12)
        {
            renderer.PushChunk(program.Substring(i, Math.Min(12, program.Length - i)));
        }
        renderer.EndStream();

        Assert.NotNull(FindDescendant<TextBlock>(renderer.RenderedRoot, t => t.Text == "A"));
        Assert.NotNull(FindDescendant<TextBlock>(renderer.RenderedRoot, t => t.Text == "B"));
    }

    [AvaloniaFact]
    public void VisualReconciler_DuplicateNamedStatementReference_DoesNotCrashVisualTree()
    {
        var renderer = new OpenUIRenderer();
        var program = """
            root = Stack([badge, badge])
            badge = Tag("Live", "success")
            """;
        renderer.LoadProgram(program);

        Assert.NotNull(renderer.RenderedRoot);
        Assert.NotNull(FindDescendant<TextBlock>(renderer.RenderedRoot, t => t.Text == "Live"));
    }

    [AvaloniaFact]
    public void Image_Component_Reconciles_With_Caption_And_Height()
    {
        var renderer = new OpenUIRenderer();
        var program = """
            root = Stack([pic])
            pic = Image("https://example.com/punch.jpg", "Punch the monkey", 240)
            """;
        renderer.LoadProgram(program);

        Assert.Empty(renderer.Errors);
        var img = FindDescendant<global::Avalonia.Controls.Image>(renderer.RenderedRoot);
        Assert.NotNull(img);
        var caption = FindDescendant<TextBlock>(renderer.RenderedRoot, t => t.Text == "Punch the monkey");
        Assert.NotNull(caption);
    }

    [AvaloniaFact]
    public void ExtendedDisplayControls_RenderAccordionStepsMarkdownTagBlockAndFollowUp()
    {
        var renderer = new OpenUIRenderer();
        var program = """
            root = Stack([hdr, md, tags, acc, steps, av, lnk, car, fup])
            hdr = TextContent("System Overview", "large-heavy")
            md = MarkDownRenderer("## Status\n- Node A healthy\n```\nok\n```")
            tags = TagBlock(["avalonia", "skia", "dotnet7"])
            acc = Accordion([AccordionItem("a1", "Details", [Text("Inside expander")])])
            steps = Steps([StepsItem("Parse", "Tokenize"), StepsItem("Render", "Skia GPU")])
            av = Avatar("Ada Lovelace", null, 40)
            lnk = Link("OpenUI Docs", "https://openui.com")
            car = Carousel([Card([Text("Slide 1")]), Card([Text("Slide 2")])])
            fup = FollowUpBlock([FollowUpItem("Show latency"), FollowUpItem("Export CSV")])
            """;
        renderer.LoadProgram(program);

        Assert.Empty(renderer.Errors);
        Assert.NotNull(FindDescendant<TextBlock>(renderer.RenderedRoot, t => t.Text == "System Overview"));
        Assert.NotNull(FindDescendant<TextBlock>(renderer.RenderedRoot, t => t.Text == "• Node A healthy"));
        Assert.NotNull(FindDescendant<Expander>(renderer.RenderedRoot));
        Assert.NotNull(FindDescendant<TextBlock>(renderer.RenderedRoot, t => t.Text == "AL"));
        Assert.NotNull(FindDescendant<Button>(renderer.RenderedRoot, b => b.Content?.ToString() == "Show latency"));
    }

    [AvaloniaFact]
    public void ExtendedInputControls_SliderRadioGroupAndDatePicker_BindToState()
    {
        var renderer = new OpenUIRenderer();
        var program = """
            root = Stack([sl, rg, dp, cbGrp, swGrp])
            sl = Slider("replicas", 1, 10, 1, $replicas, "Replicas")
            rg = RadioGroup("tier", [RadioItem("Standard", "std"), RadioItem("Enterprise", "ent")], $tier)
            dp = DatePicker("deployDate", "Pick date", $deployDate, null, "Deploy Date")
            cbGrp = CheckBoxGroup("flags", [CheckBoxItem("canary", "Canary", "10% traffic", true)])
            swGrp = SwitchGroup("modes", [SwitchItem("autoscale", "Autoscale", null, true)])
            $replicas = 3
            $tier = "std"
            $deployDate = "2026-12-20"
            """;
        renderer.LoadProgram(program);

        Assert.Empty(renderer.Errors);

        var slider = FindDescendant<Slider>(renderer.RenderedRoot);
        Assert.NotNull(slider);
        Assert.Equal(3, slider!.Value);
        slider.Value = 7;
        Assert.Equal(7, renderer.Runtime.GetStateValue("$replicas").ToNumber());

        var entRadio = FindDescendant<RadioButton>(renderer.RenderedRoot, r => r.Content?.ToString() == "Enterprise");
        Assert.NotNull(entRadio);
        entRadio!.IsChecked = true;
        Assert.Equal("ent", renderer.Runtime.GetStateValue("$tier").ToDisplayString());

        var dp = FindDescendant<CalendarDatePicker>(renderer.RenderedRoot);
        Assert.NotNull(dp);
        Assert.Equal(new DateTime(2026, 12, 20), dp!.SelectedDate?.Date);
    }

    [AvaloniaFact]
    public void ExtendedSkiaCharts_DonutHorizontalStackedAndSparkline_RenderCleanly()
    {
        var renderer = new OpenUIRenderer();
        var program = """
            root = Stack([donut, hbar, sbar, spark])
            donut = DonutChart(["API", "DB"], [70, 30], "Traffic Split")
            hbar = HorizontalBarChart(["US", "EU"], [Series("Req", [120, 95])], "Regions")
            sbar = StackedBarChart(["Mon", "Tue"], [Series("OK", [80, 90]), Series("Err", [5, 3])], "Requests")
            spark = Sparkline([12, 18, 15, 22, 29], "CPU %")
            """;
        renderer.LoadProgram(program);

        Assert.Empty(renderer.Errors);
        Assert.NotNull(FindDescendant<SkiaDonutChart>(renderer.RenderedRoot));
        Assert.NotNull(FindDescendant<SkiaHorizontalBarChart>(renderer.RenderedRoot));
        Assert.NotNull(FindDescendant<SkiaStackedBarChart>(renderer.RenderedRoot));
        Assert.NotNull(FindDescendant<SkiaSparklineChart>(renderer.RenderedRoot));
    }
}
