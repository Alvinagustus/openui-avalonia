using Avalonia.Controls;
using OpenUI.Avalonia.Controls;
using OpenUI.Avalonia.Reconciler;
using OpenUI.Lang.Values;

namespace OpenUI.Avalonia.Adapters;

internal sealed class ChartAdapter<TChart> : IComponentAdapter where TChart : OpenUIChartControl, new()
{
    public string ComponentType { get; }

    public ChartAdapter(string componentType)
    {
        ComponentType = componentType;
    }

    public Control Create(OpenUIComponent node, RenderContext ctx) => new TChart();

    public void Update(Control control, OpenUIComponent node, RenderContext ctx)
    {
        if (control is not TChart chart) return;

        var title = node.GetString("title");
        var labels = new List<string>();
        if (node.Props.TryGetValue("labels", out var lblVal) && lblVal is OpenUIArray lblArr)
        {
            foreach (var item in lblArr.Items) labels.Add(item.ToDisplayString());
        }

        var series = new List<ChartSeries>();
        if (node.Props.TryGetValue("series", out var serVal))
        {
            if (serVal is OpenUIArray serArr)
            {
                foreach (var item in serArr.Items)
                {
                    if (item is OpenUIComponent sc && sc.Type == "Series")
                    {
                        var name = sc.GetString("category", sc.GetString("label", "Series"));
                        var vals = ExtractNumbers(sc.Props.TryGetValue("values", out var vv) ? vv : null);
                        series.Add(new ChartSeries(name, vals));
                    }
                    else if (item is OpenUIObject so)
                    {
                        var name = so.Properties.TryGetValue("name", out var nv) ? nv.ToDisplayString()
                            : so.Properties.TryGetValue("category", out var cv) ? cv.ToDisplayString() : "Series";
                        var vals = ExtractNumbers(so.Properties.TryGetValue("values", out var vv) ? vv : null);
                        series.Add(new ChartSeries(name, vals));
                    }
                }

                // If series was passed directly as flat numbers (e.g. PieChart)
                if (series.Count == 0 && serArr.Items.Count > 0 && serArr.Items[0] is OpenUINumber)
                {
                    series.Add(new ChartSeries("Values", ExtractNumbers(serArr)));
                }
            }
            else if (serVal is OpenUIComponent singleSeries && singleSeries.Type == "Series")
            {
                var name = singleSeries.GetString("category", singleSeries.GetString("label", "Series"));
                var vals = ExtractNumbers(singleSeries.Props.TryGetValue("values", out var vv) ? vv : null);
                series.Add(new ChartSeries(name, vals));
            }
        }

        // Also support `values` prop directly on PieChart, DonutChart, Sparkline, etc.
        if (series.Count == 0 && node.Props.TryGetValue("values", out var directVals))
        {
            var nums = ExtractNumbers(directVals);
            if (nums.Count > 0) series.Add(new ChartSeries("Values", nums));
        }

        if (labels.Count == 0 && series.Count > 0 && series[0].Values.Count > 0)
        {
            for (var i = 0; i < series[0].Values.Count; i++)
                labels.Add($"#{i + 1}");
        }

        chart.UpdateData(title, labels, series, ctx.Theme);
    }

    private static List<double> ExtractNumbers(OpenUIValue? val)
    {
        var list = new List<double>();
        if (val is OpenUIArray arr)
        {
            foreach (var item in arr.Items) list.Add(item.ToNumber());
        }
        return list;
    }
}

internal sealed class SeriesAdapter : IComponentAdapter
{
    public string ComponentType => "Series";
    public Control Create(OpenUIComponent node, RenderContext ctx) => new Border { IsVisible = false };
    public void Update(Control control, OpenUIComponent node, RenderContext ctx) { }
}
