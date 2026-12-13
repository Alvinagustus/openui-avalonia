using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using OpenUI.Avalonia.Styling;

namespace OpenUI.Avalonia.Controls;

public sealed record ChartSeries(string Name, IReadOnlyList<double> Values);

public abstract partial class OpenUIChartControl : Control
{
    public string? Title { get; set; }
    public IReadOnlyList<string> Labels { get; set; } = Array.Empty<string>();
    public IReadOnlyList<ChartSeries> Series { get; set; } = Array.Empty<ChartSeries>();
    public new OpenUITheme Theme { get; set; } = OpenUITheme.Dark;

    protected OpenUIChartControl()
    {
        MinHeight = 230;
        ClipToBounds = true;
    }

    public void UpdateData(string? title, IReadOnlyList<string> labels, IReadOnlyList<ChartSeries> series, OpenUITheme theme)
    {
        Title = title;
        Labels = labels;
        Series = series;
        Theme = theme;
        InvalidateVisual();
    }

    protected static FormattedText MakeText(string text, double fontSize, IBrush brush, FontWeight weight = default)
    {
        var typeface = weight == default ? Typeface.Default : new Typeface(FontFamily.Default, FontStyle.Normal, weight);
        return new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, fontSize, brush);
    }

    protected internal void DrawEmptyPlaceholder(DrawingContext ctx, Rect bounds)
    {
        var bg = Theme.SunkBackground;
        ctx.DrawRectangle(bg, new Pen(Theme.BorderBrush, 1), bounds, 8, 8);
        var msg = MakeText(string.IsNullOrWhiteSpace(Title) ? "Streaming chart data..." : $"{Title} — waiting for data...", 12, Theme.TextMuted);
        ctx.DrawText(msg, new Point(Math.Max(12, (bounds.Width - msg.Width) / 2), Math.Max(12, (bounds.Height - msg.Height) / 2)));
    }

    protected double DrawTitleAndLegend(DrawingContext ctx, Rect bounds)
    {
        double top = 12;
        if (!string.IsNullOrWhiteSpace(Title))
        {
            var titleFt = MakeText(Title!, 14, Theme.TextPrimary, FontWeight.SemiBold);
            ctx.DrawText(titleFt, new Point(14, top));
            top += titleFt.Height + 6;
        }

        if (Series.Count > 0)
        {
            double x = 14;
            for (var i = 0; i < Series.Count; i++)
            {
                var color = Theme.ChartPalette[i % Theme.ChartPalette.Count];
                var brush = new SolidColorBrush(color);
                var label = string.IsNullOrWhiteSpace(Series[i].Name) ? $"Series {i + 1}" : Series[i].Name;
                var ft = MakeText(label, 11, Theme.TextSecondary);

                if (x + 14 + ft.Width > bounds.Width - 14 && x > 14)
                {
                    x = 14;
                    top += 18;
                }

                ctx.DrawRectangle(brush, null, new Rect(x, top + 3, 9, 9), 2, 2);
                ctx.DrawText(ft, new Point(x + 13, top));
                x += 24 + ft.Width;
            }
            top += 20;
        }

        return top;
    }

    protected static double Sanitize(double v) => double.IsFinite(v) ? Math.Max(0, v) : 0;

    protected (double MinVal, double MaxVal) ComputeRange()
    {
        var max = 0.0;
        var hasPositive = false;
        foreach (var s in Series)
        {
            foreach (var v in s.Values)
            {
                if (!double.IsNaN(v) && !double.IsInfinity(v))
                {
                    if (v > max) max = v;
                    if (v != 0) hasPositive = true;
                }
            }
        }
        if (!hasPositive || max <= 0) max = 10;
        return (0, max * 1.12);
    }

    protected void DrawGridAndYAxis(DrawingContext ctx, Rect plot, double maxVal)
    {
        var gridPen = new Pen(Theme.DividerBrush, 1);
        const int steps = 4;
        for (var i = 0; i <= steps; i++)
        {
            var ratio = i / (double)steps;
            var y = plot.Bottom - ratio * plot.Height;
            ctx.DrawLine(gridPen, new Point(plot.Left, y), new Point(plot.Right, y));

            var val = maxVal * ratio;
            var lbl = val >= 1000 ? $"{val / 1000:0.#}k" : $"{val:0.#}";
            var ft = MakeText(lbl, 10, Theme.TextMuted);
            ctx.DrawText(ft, new Point(Math.Max(4, plot.Left - ft.Width - 6), y - ft.Height / 2));
        }
    }
}

public sealed class SkiaBarChart : OpenUIChartControl
{
    public override void Render(DrawingContext ctx)
    {
        var bounds = new Rect(Bounds.Size);
        if (bounds.Width < 40 || bounds.Height < 40) return;

        ctx.DrawRectangle(Theme.SunkBackground, new Pen(Theme.BorderBrush, 1), bounds, 8, 8);

        var pointCount = Math.Max(Labels.Count, Series.Select(s => s.Values.Count).DefaultIfEmpty(0).Max());
        if (Series.Count == 0 || pointCount == 0)
        {
            DrawEmptyPlaceholder(ctx, bounds);
            return;
        }

        var topOffset = DrawTitleAndLegend(ctx, bounds);
        var plot = new Rect(46, topOffset + 6, Math.Max(40, bounds.Width - 62), Math.Max(40, bounds.Height - topOffset - 36));
        var (_, maxVal) = ComputeRange();
        DrawGridAndYAxis(ctx, plot, maxVal);

        var groupWidth = plot.Width / pointCount;
        var innerGroup = Math.Max(6, groupWidth * 0.72);
        var barWidth = Math.Max(4, (innerGroup - (Series.Count - 1) * 3) / Series.Count);

        for (var i = 0; i < pointCount; i++)
        {
            var groupLeft = plot.Left + i * groupWidth + (groupWidth - innerGroup) / 2;
            for (var si = 0; si < Series.Count; si++)
            {
                var val = i < Series[si].Values.Count ? Sanitize(Series[si].Values[i]) : 0;
                var barHeight = maxVal > 0 ? (val / maxVal) * plot.Height : 0;
                var bx = groupLeft + si * (barWidth + 3);
                var by = plot.Bottom - barHeight;
                var color = Theme.ChartPalette[si % Theme.ChartPalette.Count];
                var barRect = new Rect(bx, by, barWidth, Math.Max(0, barHeight));
                ctx.DrawRectangle(new SolidColorBrush(color), null, barRect, 3, 3);
            }

            if (i < Labels.Count)
            {
                var xFt = MakeText(Labels[i], 10, Theme.TextSecondary);
                var lx = plot.Left + i * groupWidth + (groupWidth - xFt.Width) / 2;
                ctx.DrawText(xFt, new Point(lx, plot.Bottom + 5));
            }
        }
    }
}

public sealed class SkiaLineChart : OpenUIChartControl
{
    public override void Render(DrawingContext ctx)
        => RenderLineOrArea(ctx, new Rect(Bounds.Size), fillArea: false);
}

public sealed class SkiaAreaChart : OpenUIChartControl
{
    public override void Render(DrawingContext ctx)
        => RenderLineOrArea(ctx, new Rect(Bounds.Size), fillArea: true);
}

partial class OpenUIChartControl
{
    protected void RenderLineOrArea(DrawingContext ctx, Rect bounds, bool fillArea)
    {
        if (bounds.Width < 40 || bounds.Height < 40) return;

        ctx.DrawRectangle(Theme.SunkBackground, new Pen(Theme.BorderBrush, 1), bounds, 8, 8);

        var pointCount = Math.Max(Labels.Count, Series.Select(s => s.Values.Count).DefaultIfEmpty(0).Max());
        if (Series.Count == 0 || pointCount == 0)
        {
            DrawEmptyPlaceholder(ctx, bounds);
            return;
        }

        var topOffset = DrawTitleAndLegend(ctx, bounds);
        var plot = new Rect(46, topOffset + 8, Math.Max(40, bounds.Width - 64), Math.Max(40, bounds.Height - topOffset - 38));
        var (_, maxVal) = ComputeRange();
        DrawGridAndYAxis(ctx, plot, maxVal);

        for (var si = 0; si < Series.Count; si++)
        {
            var vals = Series[si].Values;
            if (vals.Count == 0) continue;

            var color = Theme.ChartPalette[si % Theme.ChartPalette.Count];
            var strokeBrush = new SolidColorBrush(color);
            var pen = new Pen(strokeBrush, 2.5);

            var pts = new List<Point>(vals.Count);
            for (var i = 0; i < vals.Count; i++)
            {
                var x = vals.Count == 1
                    ? plot.Left + plot.Width / 2
                    : plot.Left + (i / (double)(Math.Max(1, pointCount - 1))) * plot.Width;
                var y = plot.Bottom - (Sanitize(vals[i]) / maxVal) * plot.Height;
                pts.Add(new Point(x, y));
            }

            if (fillArea && pts.Count >= 2)
            {
                var areaGeo = new StreamGeometry();
                using (var g = areaGeo.Open())
                {
                    g.BeginFigure(new Point(pts[0].X, plot.Bottom), isFilled: true);
                    foreach (var pt in pts) g.LineTo(pt);
                    g.LineTo(new Point(pts[^1].X, plot.Bottom));
                    g.EndFigure(isClosed: true);
                }
                var fillColor = Color.FromArgb(56, color.R, color.G, color.B);
                ctx.DrawGeometry(new SolidColorBrush(fillColor), null, areaGeo);
            }

            for (var i = 0; i < pts.Count - 1; i++)
            {
                ctx.DrawLine(pen, pts[i], pts[i + 1]);
            }

            foreach (var pt in pts)
            {
                ctx.DrawEllipse(Theme.CardBackground, pen, pt, 3.5, 3.5);
            }
        }

        var step = Math.Max(1, pointCount / 6);
        for (var i = 0; i < Labels.Count; i += step)
        {
            var x = pointCount == 1
                ? plot.Left + plot.Width / 2
                : plot.Left + (i / (double)(Math.Max(1, pointCount - 1))) * plot.Width;
            var xFt = MakeText(Labels[i], 10, Theme.TextSecondary);
            ctx.DrawText(xFt, new Point(Math.Clamp(x - xFt.Width / 2, plot.Left, Math.Max(plot.Left, plot.Right - xFt.Width)), plot.Bottom + 5));
        }
    }
}

public sealed class SkiaPieChart : OpenUIChartControl
{
    public override void Render(DrawingContext ctx)
        => RenderPieCore(this, ctx, new Rect(Bounds.Size), isDonut: false);

    internal static void RenderPieCore(OpenUIChartControl chart, DrawingContext ctx, Rect bounds, bool isDonut)
    {
        if (bounds.Width < 40 || bounds.Height < 40) return;

        var theme = chart.Theme;
        var title = chart.Title;
        var labels = chart.Labels;
        var series = chart.Series;

        var values = series.Count > 0 ? series[0].Values : Array.Empty<double>();
        var total = values.Select(Sanitize).Sum();
        if (values.Count == 0 || total <= 0)
        {
            chart.DrawEmptyPlaceholder(ctx, bounds);
            return;
        }

        ctx.DrawRectangle(theme.SunkBackground, new Pen(theme.BorderBrush, 1), bounds, 8, 8);

        double topOffset = 12;
        if (!string.IsNullOrWhiteSpace(title))
        {
            var titleFt = MakeText(title!, 14, theme.TextPrimary, FontWeight.SemiBold);
            ctx.DrawText(titleFt, new Point(14, topOffset));
            topOffset += titleFt.Height + 10;
        }

        var availH = Math.Max(60, bounds.Height - topOffset - 16);
        var radius = Math.Min((bounds.Width * 0.45) / 2, availH / 2) - 4;
        if (radius < 20) radius = 20;
        var center = new Point(20 + radius, topOffset + availH / 2);

        double startAngle = -Math.PI / 2;
        for (var i = 0; i < values.Count; i++)
        {
            var v = Sanitize(values[i]);
            if (v <= 0) continue;

            var sweep = (v / total) * Math.PI * 2;
            var color = theme.ChartPalette[i % theme.ChartPalette.Count];
            var brush = new SolidColorBrush(color);

            if (sweep >= Math.PI * 1.999)
            {
                ctx.DrawEllipse(brush, null, center, radius, radius);
            }
            else
            {
                var endAngle = startAngle + sweep;
                var p1 = new Point(center.X + radius * Math.Cos(startAngle), center.Y + radius * Math.Sin(startAngle));
                var p2 = new Point(center.X + radius * Math.Cos(endAngle), center.Y + radius * Math.Sin(endAngle));

                var geo = new StreamGeometry();
                using (var g = geo.Open())
                {
                    g.BeginFigure(center, isFilled: true);
                    g.LineTo(p1);
                    g.ArcTo(p2, new Size(radius, radius), 0, sweep > Math.PI, SweepDirection.Clockwise);
                    g.EndFigure(isClosed: true);
                }
                ctx.DrawGeometry(brush, new Pen(theme.SunkBackground, 1.5), geo);
            }
            startAngle += sweep;
        }

        if (isDonut)
        {
            ctx.DrawEllipse(theme.SunkBackground, null, center, radius * 0.52, radius * 0.52);
            var totalFt = MakeText(total >= 1000 ? $"{total / 1000:0.#}k" : $"{total:0.#}", 13, theme.TextPrimary, FontWeight.Bold);
            ctx.DrawText(totalFt, new Point(center.X - totalFt.Width / 2, center.Y - totalFt.Height / 2));
        }

        // Right-side legend
        var legendX = center.X + radius + 24;
        var legendY = topOffset + 8;
        for (var i = 0; i < values.Count; i++)
        {
            var lbl = i < labels.Count ? labels[i] : $"Slice {i + 1}";
            var pct = (Sanitize(values[i]) / total) * 100;
            var color = theme.ChartPalette[i % theme.ChartPalette.Count];
            ctx.DrawRectangle(new SolidColorBrush(color), null, new Rect(legendX, legendY + 3, 10, 10), 2, 2);
            var ft = MakeText($"{lbl}: {pct:0.#}%", 12, theme.TextSecondary);
            ctx.DrawText(ft, new Point(legendX + 16, legendY));
            legendY += 22;
        }
    }
}

public sealed class SkiaDonutChart : OpenUIChartControl
{
    public override void Render(DrawingContext ctx)
        => SkiaPieChart.RenderPieCore(this, ctx, new Rect(Bounds.Size), isDonut: true);
}

public sealed class SkiaHorizontalBarChart : OpenUIChartControl
{
    public override void Render(DrawingContext ctx)
    {
        var bounds = new Rect(Bounds.Size);
        if (bounds.Width < 40 || bounds.Height < 40) return;

        ctx.DrawRectangle(Theme.SunkBackground, new Pen(Theme.BorderBrush, 1), bounds, 8, 8);
        if (Series.Count == 0 || Labels.Count == 0)
        {
            DrawEmptyPlaceholder(ctx, bounds);
            return;
        }

        var topOffset = DrawTitleAndLegend(ctx, bounds);
        var (_, maxVal) = ComputeRange();
        var values = Series[0].Values;

        var labelColWidth = 96.0;
        var valueColWidth = 46.0;
        var plot = new Rect(
            labelColWidth,
            topOffset + 6,
            Math.Max(40, bounds.Width - labelColWidth - valueColWidth - 16),
            Math.Max(40, bounds.Height - topOffset - 18));

        var rowH = plot.Height / Math.Max(1, Labels.Count);
        var barH = Math.Min(22, Math.Max(8, rowH * 0.56));
        var brush = new SolidColorBrush(Theme.ChartPalette[0]);

        for (var i = 0; i < Labels.Count; i++)
        {
            var val = i < values.Count ? Sanitize(values[i]) : 0;
            var ratio = Math.Clamp(val / maxVal, 0, 1);
            var y = plot.Top + i * rowH + (rowH - barH) / 2;
            var w = Math.Max(2, ratio * plot.Width);

            var lblFt = MakeText(Labels[i], 11, Theme.TextSecondary);
            ctx.DrawText(lblFt, new Point(Math.Max(12, labelColWidth - lblFt.Width - 10), y + (barH - lblFt.Height) / 2));

            ctx.DrawRectangle(brush, null, new Rect(plot.Left, y, w, barH), 4, 4);

            var valText = val >= 1000 ? $"{val / 1000:0.#}k" : $"{val:0.#}";
            var valFt = MakeText(valText, 11, Theme.TextMuted);
            ctx.DrawText(valFt, new Point(plot.Left + w + 8, y + (barH - valFt.Height) / 2));
        }
    }
}

public sealed class SkiaStackedBarChart : OpenUIChartControl
{
    public override void Render(DrawingContext ctx)
    {
        var bounds = new Rect(Bounds.Size);
        if (bounds.Width < 40 || bounds.Height < 40) return;

        ctx.DrawRectangle(Theme.SunkBackground, new Pen(Theme.BorderBrush, 1), bounds, 8, 8);
        if (Series.Count == 0 || Labels.Count == 0)
        {
            DrawEmptyPlaceholder(ctx, bounds);
            return;
        }

        var topOffset = DrawTitleAndLegend(ctx, bounds);
        var plot = new Rect(44, topOffset + 8, Math.Max(40, bounds.Width - 60), Math.Max(40, bounds.Height - topOffset - 40));

        var maxStack = 0.0;
        for (var c = 0; c < Labels.Count; c++)
        {
            double sum = 0;
            foreach (var s in Series)
            {
                if (c < s.Values.Count) sum += Sanitize(s.Values[c]);
            }
            if (sum > maxStack) maxStack = sum;
        }
        var maxVal = maxStack > 0 ? maxStack * 1.12 : 10;

        DrawGridAndYAxis(ctx, plot, maxVal);

        var catCount = Labels.Count;
        var slotW = plot.Width / Math.Max(1, catCount);
        var barW = Math.Min(36, Math.Max(8, slotW * 0.56));

        for (var c = 0; c < catCount; c++)
        {
            var x = plot.Left + c * slotW + (slotW - barW) / 2;
            var currentBottom = plot.Bottom;

            for (var sIdx = 0; sIdx < Series.Count; sIdx++)
            {
                var val = c < Series[sIdx].Values.Count ? Sanitize(Series[sIdx].Values[c]) : 0;
                if (val <= 0) continue;

                var segH = (val / maxVal) * plot.Height;
                var segTop = currentBottom - segH;
                var brush = new SolidColorBrush(Theme.ChartPalette[sIdx % Theme.ChartPalette.Count]);
                ctx.DrawRectangle(brush, null, new Rect(x, segTop, barW, Math.Max(2, segH)), 3, 3);
                currentBottom = segTop;
            }

            var lblFt = MakeText(Labels[c], 10, Theme.TextMuted);
            ctx.DrawText(lblFt, new Point(plot.Left + c * slotW + (slotW - lblFt.Width) / 2, plot.Bottom + 6));
        }
    }
}

public sealed class SkiaSparklineChart : OpenUIChartControl
{
    public SkiaSparklineChart()
    {
        MinHeight = 68;
        Height = 76;
    }

    public override void Render(DrawingContext ctx)
    {
        var bounds = new Rect(Bounds.Size);
        if (bounds.Width < 40 || bounds.Height < 24) return;

        ctx.DrawRectangle(Theme.SunkBackground, new Pen(Theme.BorderBrush, 1), bounds, 8, 8);

        var rawValues = Series.Count > 0 ? Series[0].Values : Array.Empty<double>();
        var values = rawValues.Where(double.IsFinite).ToArray();
        if (values.Length == 0)
        {
            DrawEmptyPlaceholder(ctx, bounds);
            return;
        }

        double leftPad = 12;
        if (!string.IsNullOrWhiteSpace(Title))
        {
            var titleFt = MakeText(Title!, 11, Theme.TextSecondary, FontWeight.SemiBold);
            ctx.DrawText(titleFt, new Point(12, 8));
        }

        var latest = values[^1];
        var latestFt = MakeText(latest >= 1000 ? $"{latest / 1000:0.#}k" : $"{latest:0.##}", 12, Theme.TextPrimary, FontWeight.Bold);
        ctx.DrawText(latestFt, new Point(Math.Max(12, bounds.Width - latestFt.Width - 12), 7));

        var plot = new Rect(leftPad, 26, Math.Max(24, bounds.Width - 24), Math.Max(18, bounds.Height - 36));
        var minV = values.Min();
        var maxV = values.Max();
        if (Math.Abs(maxV - minV) < 1e-9) maxV = minV + 1;

        var color = Theme.ChartPalette[0];
        var strokePen = new Pen(new SolidColorBrush(color), 2.2);
        var fillBrush = new SolidColorBrush(Color.FromArgb(42, color.R, color.G, color.B));

        var pts = new Point[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            var x = values.Length == 1 ? plot.Left + plot.Width / 2 : plot.Left + (i / (double)(values.Length - 1)) * plot.Width;
            var y = plot.Bottom - ((values[i] - minV) / (maxV - minV)) * plot.Height;
            pts[i] = new Point(x, y);
        }

        if (pts.Length >= 2)
        {
            var areaGeo = new StreamGeometry();
            using (var g = areaGeo.Open())
            {
                g.BeginFigure(new Point(pts[0].X, plot.Bottom), isFilled: true);
                foreach (var pt in pts) g.LineTo(pt);
                g.LineTo(new Point(pts[^1].X, plot.Bottom));
                g.EndFigure(isClosed: true);
            }
            ctx.DrawGeometry(fillBrush, null, areaGeo);

            var lineGeo = new StreamGeometry();
            using (var g = lineGeo.Open())
            {
                g.BeginFigure(pts[0], isFilled: false);
                for (var i = 1; i < pts.Length; i++) g.LineTo(pts[i]);
                g.EndFigure(isClosed: false);
            }
            ctx.DrawGeometry(null, strokePen, lineGeo);
        }

        ctx.DrawEllipse(new SolidColorBrush(color), null, pts[^1], 3.5, 3.5);
    }
}
