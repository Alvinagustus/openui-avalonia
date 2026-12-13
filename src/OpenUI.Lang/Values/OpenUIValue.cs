using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace OpenUI.Lang.Values;

/// <summary>
/// Base type for all runtime values in OpenUI Lang.
/// </summary>
public abstract record OpenUIValue
{
    public static readonly OpenUIValue Null = OpenUINull.Instance;

    public abstract bool ToBoolean();
    public abstract double ToNumber();
    public abstract string ToDisplayString();
    public abstract JsonNode? ToJsonNode();

    public static OpenUIValue FromJsonElement(JsonElement el) => el.ValueKind switch
    {
        JsonValueKind.Null or JsonValueKind.Undefined => Null,
        JsonValueKind.True => OpenUIBool.True,
        JsonValueKind.False => OpenUIBool.False,
        JsonValueKind.Number => new OpenUINumber(el.GetDouble()),
        JsonValueKind.String => new OpenUIString(el.GetString() ?? string.Empty),
        JsonValueKind.Array => new OpenUIArray(el.EnumerateArray().Select(FromJsonElement).ToList()),
        JsonValueKind.Object => new OpenUIObject(el.EnumerateObject().ToDictionary(p => p.Name, p => FromJsonElement(p.Value))),
        _ => Null
    };

    public static double ParseJsNumber(string s)
    {
        var trimmed = s.Trim();
        if (trimmed.Length == 0) return 0;
        if (trimmed is "Infinity" or "+Infinity" or "-Infinity") return 0; // NaN/Inf never appear in OpenUI toNumber
        if (double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)
            && !double.IsNaN(d) && !double.IsInfinity(d))
        {
            return d == 0 ? 0 : d;
        }
        return 0;
    }

    /// <summary>
    /// ECMA-262 IsLooselyEqual adapted for OpenUI values (Section 3.1).
    /// </summary>
    public static bool IsLooselyEqual(OpenUIValue a, OpenUIValue b)
    {
        if (a is OpenUINull && b is OpenUINull) return true;
        if (a is OpenUINull || b is OpenUINull) return false;

        if (a is OpenUINumber na && b is OpenUINumber nb) return na.Value == nb.Value;
        if (a is OpenUIString sa && b is OpenUIString sb) return sa.Value == sb.Value;
        if (a is OpenUIBool ba && b is OpenUIBool bb) return ba.Value == bb.Value;

        if (a is OpenUINumber na2 && b is OpenUIString sb2)
        {
            return TryStrictJsNumber(sb2.Value, out var d) && na2.Value == d;
        }
        if (a is OpenUIString sa2 && b is OpenUINumber nb2)
        {
            return TryStrictJsNumber(sa2.Value, out var d) && d == nb2.Value;
        }

        if (a is OpenUIBool ba2) return IsLooselyEqual(new OpenUINumber(ba2.Value ? 1 : 0), b);
        if (b is OpenUIBool bb2) return IsLooselyEqual(a, new OpenUINumber(bb2.Value ? 1 : 0));

        return ReferenceEquals(a, b);
    }

    private static readonly Regex JsNumRegex = new(@"^[+-]?(\d+(\.\d*)?|\.\d+)([eE][+-]?\d+)?$", RegexOptions.Compiled);

    public static bool TryStrictJsNumber(string s, out double result)
    {
        var t = s.Trim();
        if (t.Length == 0)
        {
            result = 0;
            return true;
        }
        if (!JsNumRegex.IsMatch(t))
        {
            result = 0;
            return false;
        }
        if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && !double.IsNaN(d) && !double.IsInfinity(d))
        {
            result = d == 0 ? 0 : d;
            return true;
        }
        result = 0;
        return false;
    }

    public static string NumberToString(double d)
    {
        if (double.IsNaN(d)) return "NaN";
        if (double.IsPositiveInfinity(d)) return "Infinity";
        if (double.IsNegativeInfinity(d)) return "-Infinity";
        if (d == 0) return "0";
        // Match JS Number::toString for standard finite numbers
        return d.ToString("G15", CultureInfo.InvariantCulture);
    }
}

public sealed record OpenUINull : OpenUIValue
{
    public static readonly OpenUINull Instance = new();
    private OpenUINull() { }
    public override bool ToBoolean() => false;
    public override double ToNumber() => 0;
    public override string ToDisplayString() => string.Empty;
    public override JsonNode? ToJsonNode() => null;
}

public sealed record OpenUIBool(bool Value) : OpenUIValue
{
    public static readonly OpenUIBool True = new(true);
    public static readonly OpenUIBool False = new(false);
    public static OpenUIBool From(bool v) => v ? True : False;

    public override bool ToBoolean() => Value;
    public override double ToNumber() => Value ? 1 : 0;
    public override string ToDisplayString() => Value ? "true" : "false";
    public override JsonNode? ToJsonNode() => JsonValue.Create(Value);
}

public sealed record OpenUINumber(double Value) : OpenUIValue
{
    public override bool ToBoolean() => Value != 0 && !double.IsNaN(Value);
    public override double ToNumber() => double.IsNaN(Value) || double.IsInfinity(Value) ? 0 : (Value == 0 ? 0 : Value);
    public override string ToDisplayString() => NumberToString(Value);
    public override JsonNode? ToJsonNode()
    {
        if (double.IsInteger(Value) && Value >= long.MinValue && Value <= long.MaxValue)
            return JsonValue.Create((long)Value);
        return JsonValue.Create(Value);
    }
}

public sealed record OpenUIString(string Value) : OpenUIValue
{
    public override bool ToBoolean() => Value.Length > 0;
    public override double ToNumber() => ParseJsNumber(Value);
    public override string ToDisplayString() => Value;
    public override JsonNode? ToJsonNode() => JsonValue.Create(Value);
}

public sealed record OpenUIArray(IReadOnlyList<OpenUIValue> Items) : OpenUIValue
{
    public override bool ToBoolean() => true;
    public override double ToNumber() => 0;
    public override string ToDisplayString() => string.Join(",", Items.Select(i => i.ToDisplayString()));
    public override JsonNode? ToJsonNode()
    {
        var arr = new JsonArray();
        foreach (var item in Items) arr.Add(item.ToJsonNode());
        return arr;
    }
}

public sealed record OpenUIObject(IReadOnlyDictionary<string, OpenUIValue> Properties) : OpenUIValue
{
    public override bool ToBoolean() => true;
    public override double ToNumber() => 0;
    public override string ToDisplayString() => "[object Object]";
    public override JsonNode? ToJsonNode()
    {
        var obj = new JsonObject();
        foreach (var kv in Properties) obj[kv.Key] = kv.Value.ToJsonNode();
        return obj;
    }
}

public sealed record OpenUIComponent(
    string Type,
    IReadOnlyDictionary<string, OpenUIValue> Props,
    string? StatementId = null
) : OpenUIValue
{
    public override bool ToBoolean() => true;
    public override double ToNumber() => 0;
    public override string ToDisplayString() => $"<{Type}>";
    public override JsonNode? ToJsonNode()
    {
        var propsObj = new JsonObject();
        foreach (var kv in Props)
        {
            if (kv.Value is OpenUINull) continue;
            propsObj[kv.Key] = kv.Value.ToJsonNode();
        }
        return new JsonObject
        {
            ["type"] = Type,
            ["props"] = propsObj
        };
    }
}

public sealed record ActionCall(string Name, IReadOnlyList<OpenUIValue> Args, string? RawTarget = null);

public sealed record OpenUIActionList(IReadOnlyList<ActionCall> Actions) : OpenUIValue
{
    public override bool ToBoolean() => true;
    public override double ToNumber() => 0;
    public override string ToDisplayString() => "[Action]";
    public override JsonNode? ToJsonNode()
    {
        var arr = new JsonArray();
        foreach (var act in Actions)
        {
            var argsArr = new JsonArray();
            foreach (var arg in act.Args)
            {
                argsArr.Add(arg.ToJsonNode());
            }
            arr.Add(new JsonObject
            {
                ["action"] = act.Name,
                ["args"] = argsArr
            });
        }
        return new JsonObject { ["actions"] = arr };
    }
}

public sealed record OpenUIBinding(string StateName) : OpenUIValue
{
    public override bool ToBoolean() => true;
    public override double ToNumber() => 0;
    public override string ToDisplayString() => StateName;
    public override JsonNode? ToJsonNode() => new JsonObject { ["$binding"] = StateName };
}
