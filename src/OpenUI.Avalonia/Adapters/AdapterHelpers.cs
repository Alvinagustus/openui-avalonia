using OpenUI.Lang.Values;

namespace OpenUI.Avalonia.Adapters;

internal static class AdapterHelpers
{
    public static string GetString(this OpenUIComponent node, string prop, string fallback = "")
    {
        if (!node.Props.TryGetValue(prop, out var val) || val is OpenUINull) return fallback;
        return val.ToDisplayString();
    }

    public static double? GetNumber(this OpenUIComponent node, string prop)
    {
        if (!node.Props.TryGetValue(prop, out var val) || val is OpenUINull) return null;
        if (val is OpenUINumber n) return n.Value;
        return double.TryParse(val.ToDisplayString(), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
    }

    public static bool GetBool(this OpenUIComponent node, string prop, bool fallback = false)
    {
        if (!node.Props.TryGetValue(prop, out var val) || val is OpenUINull) return fallback;
        return val.ToBoolean();
    }

    public static IEnumerable<OpenUIComponent> GetComponents(this OpenUIComponent node, string prop)
    {
        if (!node.Props.TryGetValue(prop, out var val)) yield break;
        if (val is OpenUIComponent single)
        {
            yield return single;
        }
        else if (val is OpenUIArray arr)
        {
            foreach (var item in arr.Items)
            {
                if (item is OpenUIComponent c) yield return c;
            }
        }
    }

    public static string NodeKey(OpenUIComponent node, string fallback = "")
        => !string.IsNullOrEmpty(node.StatementId) ? node.StatementId! : $"{node.Type}:{fallback}";
}
