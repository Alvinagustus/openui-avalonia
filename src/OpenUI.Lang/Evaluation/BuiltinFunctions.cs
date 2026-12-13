using System.Globalization;
using OpenUI.Lang.Values;

namespace OpenUI.Lang.Evaluation;

public static class BuiltinFunctions
{
    public static readonly HashSet<string> Names = new(StringComparer.Ordinal)
    {
        "Count", "First", "Last", "Sum", "Avg", "Min", "Max",
        "Filter", "Sort", "Round", "Abs", "Floor", "Ceil", "Each"
    };

    public static OpenUIValue Evaluate(string name, IReadOnlyList<OpenUIValue> args)
    {
        return name switch
        {
            "Count" => Count(args),
            "First" => First(args),
            "Last" => Last(args),
            "Sum" => Sum(args),
            "Avg" => Avg(args),
            "Min" => Min(args),
            "Max" => Max(args),
            "Filter" => Filter(args),
            "Sort" => Sort(args),
            "Round" => Round(args),
            "Abs" => MapMath(args.Count > 0 ? args[0] : OpenUIValue.Null, Math.Abs),
            "Floor" => MapMath(args.Count > 0 ? args[0] : OpenUIValue.Null, Math.Floor),
            "Ceil" => MapMath(args.Count > 0 ? args[0] : OpenUIValue.Null, Math.Ceiling),
            _ => OpenUIValue.Null
        };
    }

    private static OpenUIValue Count(IReadOnlyList<OpenUIValue> args)
        => new OpenUINumber(args.Count > 0 && args[0] is OpenUIArray arr ? arr.Items.Count : 0);

    private static OpenUIValue First(IReadOnlyList<OpenUIValue> args)
        => args.Count > 0 && args[0] is OpenUIArray arr && arr.Items.Count > 0 ? arr.Items[0] : OpenUIValue.Null;

    private static OpenUIValue Last(IReadOnlyList<OpenUIValue> args)
        => args.Count > 0 && args[0] is OpenUIArray arr && arr.Items.Count > 0 ? arr.Items[^1] : OpenUIValue.Null;

    private static OpenUIValue Sum(IReadOnlyList<OpenUIValue> args)
    {
        if (args.Count == 0 || args[0] is not OpenUIArray arr) return new OpenUINumber(0);
        double total = 0;
        foreach (var item in arr.Items) total += item.ToNumber();
        return new OpenUINumber(total);
    }

    private static OpenUIValue Avg(IReadOnlyList<OpenUIValue> args)
    {
        if (args.Count == 0 || args[0] is not OpenUIArray arr || arr.Items.Count == 0) return new OpenUINumber(0);
        double total = 0;
        foreach (var item in arr.Items) total += item.ToNumber();
        return new OpenUINumber(total / arr.Items.Count);
    }

    private static OpenUIValue Min(IReadOnlyList<OpenUIValue> args)
    {
        if (args.Count == 0 || args[0] is not OpenUIArray arr || arr.Items.Count == 0) return new OpenUINumber(0);
        var min = double.PositiveInfinity;
        foreach (var item in arr.Items)
        {
            var n = item.ToNumber();
            if (n < min) min = n;
        }
        return new OpenUINumber(double.IsInfinity(min) ? 0 : min);
    }

    private static OpenUIValue Max(IReadOnlyList<OpenUIValue> args)
    {
        if (args.Count == 0 || args[0] is not OpenUIArray arr || arr.Items.Count == 0) return new OpenUINumber(0);
        var max = double.NegativeInfinity;
        foreach (var item in arr.Items)
        {
            var n = item.ToNumber();
            if (n > max) max = n;
        }
        return new OpenUINumber(double.IsInfinity(max) ? 0 : max);
    }

    private static OpenUIValue Filter(IReadOnlyList<OpenUIValue> args)
    {
        if (args.Count == 0 || args[0] is not OpenUIArray arr) return new OpenUIArray(Array.Empty<OpenUIValue>());
        var field = args.Count > 1 ? args[1].ToDisplayString() : string.Empty;
        var op = args.Count > 2 && args[2] is not OpenUINull ? args[2].ToDisplayString() : "==";
        if (string.IsNullOrEmpty(op)) op = "==";
        var target = args.Count > 3 ? args[3] : OpenUIValue.Null;

        var result = new List<OpenUIValue>();
        foreach (var item in arr.Items)
        {
            var val = string.IsNullOrEmpty(field) ? item : ReadDotPath(item, field);
            var match = op switch
            {
                "==" => OpenUIValue.IsLooselyEqual(val, target),
                "!=" => !OpenUIValue.IsLooselyEqual(val, target),
                ">" => val.ToNumber() > target.ToNumber(),
                "<" => val.ToNumber() < target.ToNumber(),
                ">=" => val.ToNumber() >= target.ToNumber(),
                "<=" => val.ToNumber() <= target.ToNumber(),
                "contains" => val.ToDisplayString().Contains(target.ToDisplayString(), StringComparison.Ordinal),
                _ => false
            };
            if (match) result.Add(item);
        }
        return new OpenUIArray(result);
    }

    private static OpenUIValue Sort(IReadOnlyList<OpenUIValue> args)
    {
        if (args.Count == 0) return OpenUIValue.Null;
        if (args[0] is not OpenUIArray arr) return args[0];

        var field = args.Count > 1 ? args[1].ToDisplayString() : string.Empty;
        var desc = args.Count > 2 && args[2].ToDisplayString() == "desc";

        var indexed = arr.Items.Select((item, idx) => (Item: item, Index: idx)).ToList();
        indexed.Sort((a, b) =>
        {
            var va = string.IsNullOrEmpty(field) ? a.Item : ReadDotPath(a.Item, field);
            var vb = string.IsNullOrEmpty(field) ? b.Item : ReadDotPath(b.Item, field);

            int cmp;
            if (TryAsSortNumber(va, out var na) && TryAsSortNumber(vb, out var nb))
            {
                cmp = na.CompareTo(nb);
            }
            else
            {
                var sa = va is OpenUINull ? string.Empty : va.ToDisplayString();
                var sb = vb is OpenUINull ? string.Empty : vb.ToDisplayString();
                cmp = string.Compare(sa, sb, CultureInfo.CurrentCulture, CompareOptions.None);
            }

            if (cmp == 0) return a.Index.CompareTo(b.Index);
            return desc ? -cmp : cmp;
        });

        return new OpenUIArray(indexed.Select(x => x.Item).ToList());
    }

    private static bool TryAsSortNumber(OpenUIValue v, out double num)
    {
        if (v is OpenUINumber n)
        {
            num = n.Value;
            return true;
        }
        if (v is OpenUIString s && !string.IsNullOrWhiteSpace(s.Value) && OpenUIValue.TryStrictJsNumber(s.Value, out num))
        {
            return true;
        }
        num = 0;
        return false;
    }

    private static OpenUIValue Round(IReadOnlyList<OpenUIValue> args)
    {
        var input = args.Count > 0 ? args[0] : OpenUIValue.Null;
        var decimals = args.Count > 1 && args[1] is not OpenUINull ? (int)args[1].ToNumber() : 0;
        if (decimals < 0) decimals = 0;
        var factor = Math.Pow(10, decimals);

        return MapMath(input, x =>
        {
            var rounded = Math.Floor(x * factor + 0.5) / factor;
            return rounded == 0 ? 0 : rounded;
        });
    }

    private static OpenUIValue MapMath(OpenUIValue input, Func<double, double> fn)
    {
        if (input is OpenUIArray arr)
        {
            return new OpenUIArray(arr.Items.Select(item => MapMath(item, fn)).ToList());
        }
        var res = fn(input.ToNumber());
        return new OpenUINumber(res == 0 ? 0 : res);
    }

    public static OpenUIValue ReadDotPath(OpenUIValue target, string dotPath)
    {
        var current = target;
        foreach (var part in dotPath.Split('.'))
        {
            if (current is OpenUIObject obj)
            {
                current = obj.Properties.TryGetValue(part, out var v) ? v : OpenUIValue.Null;
            }
            else
            {
                return OpenUIValue.Null;
            }
        }
        return current;
    }
}
