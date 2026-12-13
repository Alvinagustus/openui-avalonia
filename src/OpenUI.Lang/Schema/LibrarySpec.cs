using System.Text.Json;
using System.Text.RegularExpressions;
using OpenUI.Lang.Values;

namespace OpenUI.Lang.Schema;

public sealed class PropSpec
{
    public required string Name { get; init; }
    public required JsonElement Schema { get; init; }
    public bool IsRequired { get; init; }
    public bool IsBindable { get; init; }
    public bool IsActionPosition { get; init; }
    public OpenUIValue? DefaultValue { get; init; }
    public IReadOnlyList<string>? EnumValues { get; init; }
    public string? JsonType { get; init; }
    public bool IsComponentOnly { get; init; }
    public bool IsComponentArray { get; init; }
    public IReadOnlyList<string>? AllowedComponentRefs { get; init; }
    public IReadOnlyList<string>? AllowedArrayComponentRefs { get; init; }
    public JsonElement? ArrayItemSchema { get; init; }
    public bool ArrayItemIsComponentOnly { get; init; }
}

public sealed class ComponentSpec
{
    public required string Name { get; init; }
    public string? Signature { get; init; }
    public string? Description { get; init; }
    public required IReadOnlyList<PropSpec> Props { get; init; }
    public string Hint { get; init; } = string.Empty;
}

public sealed class FunctionSpec
{
    public required string Name { get; init; }
    public required IReadOnlyList<PropSpec> Params { get; init; }
    public JsonElement? Returns { get; init; }
    public string Hint { get; init; } = string.Empty;
}

public sealed class ActionSpec
{
    public required string Name { get; init; }
    public required IReadOnlyList<PropSpec> Params { get; init; }
    public string Hint { get; init; } = string.Empty;
}

public sealed class LibrarySpec
{
    public string Id { get; init; } = "default";
    public string Version { get; init; } = "1.0.0";
    public string? Root { get; init; }
    public IReadOnlyDictionary<string, ComponentSpec> Components { get; init; } = new Dictionary<string, ComponentSpec>();
    public IReadOnlyDictionary<string, FunctionSpec> Functions { get; init; } = new Dictionary<string, FunctionSpec>();
    public IReadOnlyDictionary<string, ActionSpec> Actions { get; init; } = new Dictionary<string, ActionSpec>();

    public static LibrarySpec FromJsonFile(string path) => FromJson(File.ReadAllText(path));

    public static LibrarySpec FromJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var rootEl = doc.RootElement;

        var id = rootEl.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String ? idEl.GetString()! : "default";
        var version = rootEl.TryGetProperty("version", out var verEl) && verEl.ValueKind == JsonValueKind.String ? verEl.GetString()! : "1.0.0";
        var rootComp = rootEl.TryGetProperty("root", out var rootCompEl) && rootCompEl.ValueKind == JsonValueKind.String ? rootCompEl.GetString() : null;

        var compSignatures = new Dictionary<string, string>();
        if (rootEl.TryGetProperty("components", out var compsMeta) && compsMeta.ValueKind == JsonValueKind.Object)
        {
            foreach (var p in compsMeta.EnumerateObject())
            {
                if (p.Value.TryGetProperty("signature", out var sigEl) && sigEl.ValueKind == JsonValueKind.String)
                {
                    compSignatures[p.Name] = sigEl.GetString()!;
                }
            }
        }

        var components = new Dictionary<string, ComponentSpec>(StringComparer.Ordinal);
        var functions = new Dictionary<string, FunctionSpec>(StringComparer.Ordinal);
        var actions = new Dictionary<string, ActionSpec>(StringComparer.Ordinal);

        if (rootEl.TryGetProperty("schema", out var schemaEl) && schemaEl.ValueKind == JsonValueKind.Object)
        {
            var topProps = new HashSet<string>(StringComparer.Ordinal);
            if (schemaEl.TryGetProperty("properties", out var propsEl) && propsEl.ValueKind == JsonValueKind.Object)
            {
                foreach (var p in propsEl.EnumerateObject()) topProps.Add(p.Name);
            }

            if (schemaEl.TryGetProperty("$defs", out var defsEl) && defsEl.ValueKind == JsonValueKind.Object)
            {
                // Component defs are those referenced in schema.properties (or all non-action defs)
                foreach (var defProp in defsEl.EnumerateObject())
                {
                    if (!topProps.Contains(defProp.Name) && topProps.Count > 0) continue;
                    compSignatures.TryGetValue(defProp.Name, out var sig);
                    var bindableSet = ParseBindableParams(sig);
                    var props = ParseObjectProps(defProp.Value, bindableSet, topProps);
                    var hint = BuildHint(defProp.Name, props);
                    components[defProp.Name] = new ComponentSpec
                    {
                        Name = defProp.Name,
                        Signature = sig,
                        Props = props,
                        Hint = hint
                    };
                }
            }

            if (schemaEl.TryGetProperty("functions", out var funcsEl) && funcsEl.ValueKind == JsonValueKind.Object)
            {
                foreach (var fProp in funcsEl.EnumerateObject())
                {
                    var fObj = fProp.Value;
                    var pList = fObj.TryGetProperty("params", out var paramsEl)
                        ? ParseObjectProps(paramsEl, new HashSet<string>(), topProps)
                        : Array.Empty<PropSpec>();
                    JsonElement? retEl = fObj.TryGetProperty("returns", out var r) ? r.Clone() : null;
                    functions[fProp.Name] = new FunctionSpec
                    {
                        Name = fProp.Name,
                        Params = pList,
                        Returns = retEl,
                        Hint = BuildHint("@" + fProp.Name, pList)
                    };
                }
            }

            if (schemaEl.TryGetProperty("actions", out var actsEl) && actsEl.ValueKind == JsonValueKind.Object)
            {
                foreach (var aProp in actsEl.EnumerateObject())
                {
                    var aObj = aProp.Value;
                    var pList = aObj.TryGetProperty("params", out var paramsEl)
                        ? ParseObjectProps(paramsEl, new HashSet<string>(), topProps)
                        : Array.Empty<PropSpec>();
                    actions[aProp.Name] = new ActionSpec
                    {
                        Name = aProp.Name,
                        Params = pList,
                        Hint = BuildHint("@" + aProp.Name, pList)
                    };
                }
            }
        }

        return new LibrarySpec
        {
            Id = id,
            Version = version,
            Root = rootComp,
            Components = components,
            Functions = functions,
            Actions = actions
        };
    }

    private static HashSet<string> ParseBindableParams(string? signature)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        if (string.IsNullOrEmpty(signature)) return result;
        foreach (Match m in Regex.Matches(signature, @"([a-zA-Z_][a-zA-Z0-9_]*)\??\s*:\s*\$binding<"))
        {
            result.Add(m.Groups[1].Value);
        }
        return result;
    }

    private static IReadOnlyList<PropSpec> ParseObjectProps(JsonElement objSchema, HashSet<string> bindableSet, HashSet<string> componentNames)
    {
        var requiredSet = new HashSet<string>(StringComparer.Ordinal);
        if (objSchema.TryGetProperty("required", out var reqEl) && reqEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var r in reqEl.EnumerateArray())
            {
                if (r.ValueKind == JsonValueKind.String) requiredSet.Add(r.GetString()!);
            }
        }

        var list = new List<PropSpec>();
        if (!objSchema.TryGetProperty("properties", out var propsEl) || propsEl.ValueKind != JsonValueKind.Object)
            return list;

        foreach (var p in propsEl.EnumerateObject())
        {
            var s = p.Value.Clone();
            var isReq = requiredSet.Contains(p.Name);
            var isBindable = bindableSet.Contains(p.Name);
            OpenUIValue? defVal = s.TryGetProperty("default", out var dEl) ? OpenUIValue.FromJsonElement(dEl) : null;
            var jsonType = s.TryGetProperty("type", out var tEl) && tEl.ValueKind == JsonValueKind.String ? tEl.GetString() : null;

            List<string>? enumVals = null;
            if (s.TryGetProperty("enum", out var eEl) && eEl.ValueKind == JsonValueKind.Array)
            {
                enumVals = eEl.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToList();
            }

            var isActionPos = IsActionRefSchema(s);
            var compRefs = ExtractComponentRefs(s, componentNames, out var isCompOnly);

            JsonElement? arrItemSchema = null;
            List<string>? arrCompRefs = null;
            var arrItemCompOnly = false;
            if (jsonType == "array" && s.TryGetProperty("items", out var itemsEl))
            {
                arrItemSchema = itemsEl.Clone();
                arrCompRefs = ExtractComponentRefs(itemsEl, componentNames, out arrItemCompOnly);
            }

            list.Add(new PropSpec
            {
                Name = p.Name,
                Schema = s,
                IsRequired = isReq,
                IsBindable = isBindable,
                IsActionPosition = isActionPos,
                DefaultValue = defVal,
                EnumValues = enumVals,
                JsonType = jsonType,
                IsComponentOnly = isCompOnly,
                IsComponentArray = arrItemCompOnly,
                AllowedComponentRefs = compRefs,
                AllowedArrayComponentRefs = arrCompRefs,
                ArrayItemSchema = arrItemSchema,
                ArrayItemIsComponentOnly = arrItemCompOnly
            });
        }

        return list;
    }

    private static bool IsActionRefSchema(JsonElement s)
    {
        if (s.TryGetProperty("$ref", out var refEl) && refEl.ValueKind == JsonValueKind.String)
        {
            var r = refEl.GetString()!;
            if (r.EndsWith("/ActionExpression", StringComparison.Ordinal) || r.EndsWith("/OpenUrl", StringComparison.Ordinal))
                return true;
        }
        if (s.TryGetProperty("anyOf", out var anyEl) && anyEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in anyEl.EnumerateArray())
            {
                if (item.TryGetProperty("$ref", out var ir) && ir.ValueKind == JsonValueKind.String)
                {
                    var rs = ir.GetString()!;
                    if (rs.Contains("Action", StringComparison.Ordinal) || rs.EndsWith("/OpenUrl", StringComparison.Ordinal) || rs.EndsWith("/CopyToClipboard", StringComparison.Ordinal))
                        return true;
                }
            }
        }
        return false;
    }

    private static List<string>? ExtractComponentRefs(JsonElement s, HashSet<string> componentNames, out bool allComponentRefs)
    {
        allComponentRefs = false;
        if (s.TryGetProperty("$ref", out var refEl) && refEl.ValueKind == JsonValueKind.String)
        {
            var name = RefTarget(refEl.GetString()!);
            if (componentNames.Contains(name))
            {
                allComponentRefs = true;
                return new List<string> { name };
            }
            return null;
        }
        if (s.TryGetProperty("anyOf", out var anyEl) && anyEl.ValueKind == JsonValueKind.Array)
        {
            var refs = new List<string>();
            var count = 0;
            foreach (var item in anyEl.EnumerateArray())
            {
                count++;
                if (item.TryGetProperty("$ref", out var ir) && ir.ValueKind == JsonValueKind.String)
                {
                    var name = RefTarget(ir.GetString()!);
                    if (componentNames.Contains(name))
                    {
                        refs.Add(name);
                        continue;
                    }
                }
                return null;
            }
            if (count > 0 && refs.Count == count)
            {
                allComponentRefs = true;
                return refs;
            }
        }
        return null;
    }

    private static string RefTarget(string refStr)
    {
        var idx = refStr.LastIndexOf('/');
        return idx >= 0 ? refStr[(idx + 1)..] : refStr;
    }

    private static string BuildHint(string name, IReadOnlyList<PropSpec> props)
    {
        var args = string.Join(", ", props.Select(p => p.IsRequired ? p.Name + "*" : p.Name));
        return $"Signature: {name}({args}). * marks required";
    }
}
