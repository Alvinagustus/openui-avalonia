using System.Globalization;
using System.Text.RegularExpressions;
using OpenUI.Lang.Values;

namespace OpenUI.Lang.Evaluation;

/// <summary>
/// Section 5.4 Validation rules.
/// </summary>
public static class Validator
{
    private static readonly Regex EmailRegex = new(@"^[^\s@]+@[^\s@]+\.[^\s@]+$", RegexOptions.Compiled);

    public static string? Validate(OpenUIValue value, OpenUIObject? rules)
    {
        if (rules == null || rules.Properties.Count == 0) return null;

        var isEmpty = IsEmpty(value);

        if (rules.Properties.TryGetValue("required", out var req) && req.ToBoolean() && isEmpty)
            return "This field is required";

        // Section 5.4: Every rule except required skips empty values
        if (isEmpty) return null;

        var strVal = value.ToDisplayString();

        if (rules.Properties.TryGetValue("email", out var email) && email.ToBoolean())
        {
            if (!EmailRegex.IsMatch(strVal)) return "Invalid email address";
        }

        if (rules.Properties.TryGetValue("url", out var url) && url.ToBoolean())
        {
            if (!Uri.TryCreate(strVal, UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.Scheme) || string.IsNullOrEmpty(uri.Host))
                return "Invalid URL";
        }

        if (rules.Properties.TryGetValue("numeric", out var numRule) && numRule.ToBoolean())
        {
            var ok = value is OpenUINumber n && !double.IsNaN(n.Value);
            if (!ok)
            {
                ok = !string.IsNullOrWhiteSpace(strVal) && TryJsParseFloat(strVal);
            }
            if (!ok) return "Must be numeric";
        }

        if (rules.Properties.TryGetValue("minLength", out var minLen) && minLen is OpenUINumber minLenNum)
        {
            if (strVal.Length < (int)minLenNum.Value) return $"Minimum length is {(int)minLenNum.Value}";
        }

        if (rules.Properties.TryGetValue("maxLength", out var maxLen) && maxLen is OpenUINumber maxLenNum)
        {
            if (strVal.Length > (int)maxLenNum.Value) return $"Maximum length is {(int)maxLenNum.Value}";
        }

        if (rules.Properties.TryGetValue("min", out var minVal) && minVal is OpenUINumber minNum)
        {
            var num = value is OpenUINumber vn ? vn.Value : (TryParseDouble(strVal, out var pd) ? pd : double.NaN);
            if (double.IsNaN(num) || num < minNum.Value) return $"Minimum value is {minNum.Value}";
        }

        if (rules.Properties.TryGetValue("max", out var maxVal) && maxVal is OpenUINumber maxNum)
        {
            var num = value is OpenUINumber vn ? vn.Value : (TryParseDouble(strVal, out var pd) ? pd : double.NaN);
            if (double.IsNaN(num) || num > maxNum.Value) return $"Maximum value is {maxNum.Value}";
        }

        if (rules.Properties.TryGetValue("pattern", out var pat) && pat is OpenUIString patStr)
        {
            try
            {
                if (!Regex.IsMatch(strVal, patStr.Value)) return "Invalid format";
            }
            catch
            {
                return "Invalid format";
            }
        }

        return null;
    }

    private static bool IsEmpty(OpenUIValue v) => v switch
    {
        OpenUINull => true,
        OpenUIString s => s.Value.Length == 0,
        OpenUIArray a => a.Items.Count == 0,
        OpenUIObject o => o.Properties.Count == 0,
        _ => false
    };

    private static bool TryJsParseFloat(string s)
    {
        var t = s.TrimStart();
        if (t.Length == 0) return false;
        // Extract leading float prefix like JS parseFloat
        var m = Regex.Match(t, @"^[+-]?(\d+(\.\d*)?|\.\d+)([eE][+-]?\d+)?");
        return m.Success && double.TryParse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && !double.IsNaN(d);
    }

    private static bool TryParseDouble(string s, out double d)
    {
        return double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out d) && !double.IsNaN(d);
    }
}
