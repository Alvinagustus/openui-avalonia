using System.Text;
using System.Text.RegularExpressions;
using OpenUI.Lang.Schema;
using OpenUI.Lang.Values;

namespace OpenUI.Lang.Evaluation;

/// <summary>
/// Section 9.2 Serialization: round-trips an evaluated tree back to OpenUI Lang source text.
/// </summary>
public static class Serializer
{
    private static readonly Regex ValidKeyRegex = new(@"^[a-zA-Z_][a-zA-Z0-9_]*$", RegexOptions.Compiled);

    public static string Serialize(OpenUIComponent root, LibrarySpec library, IReadOnlyDictionary<string, OpenUIValue>? state = null)
    {
        var lines = new List<string>();
        var counter = 0;

        string EmitComponent(OpenUIComponent comp, bool isRoot)
        {
            var args = new List<string>();
            if (library.Components.TryGetValue(comp.Type, out var spec))
            {
                foreach (var prop in spec.Props)
                {
                    if (comp.Props.TryGetValue(prop.Name, out var val))
                    {
                        args.Add(SerializeValue(val));
                    }
                    else
                    {
                        args.Add("null");
                    }
                }
                // Trim trailing nulls
                while (args.Count > 0 && args[^1] == "null")
                {
                    args.RemoveAt(args.Count - 1);
                }
            }

            var callText = $"{comp.Type}({string.Join(", ", args)})";
            if (isRoot)
            {
                lines.Insert(0, $"root = {callText}");
                return "root";
            }

            var name = $"n{++counter}";
            lines.Add($"{name} = {callText}");
            return name;
        }

        string SerializeValue(OpenUIValue v) => v switch
        {
            OpenUINull => "null",
            OpenUIBool b => b.Value ? "true" : "false",
            OpenUINumber n => n.ToDisplayString(),
            OpenUIString s => QuoteString(s.Value),
            OpenUIBinding b => b.StateName,
            OpenUIComponent c => EmitComponent(c, isRoot: false),
            OpenUIArray a => "[" + string.Join(", ", a.Items.Select(SerializeValue)) + "]",
            OpenUIObject o => "{ " + string.Join(", ", o.Properties.Select(kv =>
                $"{(ValidKeyRegex.IsMatch(kv.Key) ? kv.Key : QuoteString(kv.Key))}: {SerializeValue(kv.Value)}")) + " }",
            OpenUIActionList al => SerializeActionList(al),
            _ => "null"
        };

        string SerializeActionList(OpenUIActionList al)
        {
            if (al.Actions.Count == 1) return SerializeAction(al.Actions[0]);
            return "Action([" + string.Join(", ", al.Actions.Select(SerializeAction)) + "])";
        }

        string SerializeAction(ActionCall ac)
        {
            var argsStr = string.Join(", ", ac.Args.Select(SerializeValue));
            return $"@{ac.Name}({argsStr})";
        }

        EmitComponent(root, isRoot: true);

        if (state != null)
        {
            foreach (var kv in state)
            {
                lines.Add($"{kv.Key} = {SerializeValue(kv.Value)}");
            }
        }

        return string.Join("\n", lines);
    }

    private static string QuoteString(string s)
    {
        var sb = new StringBuilder(s.Length + 2);
        sb.Append('"');
        foreach (var c in s)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\t': sb.Append("\\t"); break;
                case '\r': sb.Append("\\r"); break;
                default: sb.Append(c); break;
            }
        }
        sb.Append('"');
        return sb.ToString();
    }
}
