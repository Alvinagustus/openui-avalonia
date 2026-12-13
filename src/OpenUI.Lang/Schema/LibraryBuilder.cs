using System.Text.Json;
using System.Text.Json.Nodes;
using OpenUI.Lang.Values;

namespace OpenUI.Lang.Schema;

public enum PropKind
{
    String,
    Number,
    Boolean,
    Array,
    Object,
    Any,
    Component,
    ComponentArray,
    Action
}

/// <summary>
/// Fluent C# builder for constructing OpenUI <see cref="LibrarySpec"/> definitions without hand-writing JSON.
/// </summary>
public sealed class LibraryBuilder
{
    private readonly string _id;
    private readonly string _version;
    private string? _root;
    private readonly Dictionary<string, ComponentSpec> _components = new(StringComparer.Ordinal);
    private readonly Dictionary<string, FunctionSpec> _functions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ActionSpec> _actions = new(StringComparer.Ordinal);

    public LibraryBuilder(string id = "custom", string version = "1.0.0")
    {
        _id = id;
        _version = version;
    }

    public LibraryBuilder WithRoot(string componentName)
    {
        _root = componentName;
        return this;
    }

    public LibraryBuilder Component(string name, Action<ComponentBuilder> configure, string? description = null)
    {
        var cb = new ComponentBuilder(name, isActionOrFunction: false);
        configure(cb);
        var props = cb.BuildProps();
        var args = string.Join(", ", props.Select(p => p.IsRequired ? p.Name + "*" : p.Name));
        _components[name] = new ComponentSpec
        {
            Name = name,
            Signature = cb.BuildSignature(),
            Description = description,
            Props = props,
            Hint = $"Signature: {name}({args}). * marks required"
        };
        return this;
    }

    public LibraryBuilder Action(string name, Action<ComponentBuilder> configure)
    {
        var cb = new ComponentBuilder(name, isActionOrFunction: true);
        configure(cb);
        var props = cb.BuildProps();
        var args = string.Join(", ", props.Select(p => p.IsRequired ? p.Name + "*" : p.Name));
        _actions[name] = new ActionSpec
        {
            Name = name,
            Params = props,
            Hint = $"Signature: @{name}({args}). * marks required"
        };
        return this;
    }

    public LibraryBuilder Function(string name, Action<ComponentBuilder> configure)
    {
        var cb = new ComponentBuilder(name, isActionOrFunction: true);
        configure(cb);
        var props = cb.BuildProps();
        var args = string.Join(", ", props.Select(p => p.IsRequired ? p.Name + "*" : p.Name));
        _functions[name] = new FunctionSpec
        {
            Name = name,
            Params = props,
            Hint = $"Signature: @{name}({args}). * marks required"
        };
        return this;
    }

    public LibrarySpec Build()
    {
        return new LibrarySpec
        {
            Id = _id,
            Version = _version,
            Root = _root,
            Components = _components,
            Functions = _functions,
            Actions = _actions
        };
    }
}

public sealed class ComponentBuilder
{
    private readonly string _name;
    private readonly bool _isActionOrFunction;
    private readonly List<PropSpec> _props = new();
    private readonly List<string> _sigParts = new();

    internal ComponentBuilder(string name, bool isActionOrFunction)
    {
        _name = name;
        _isActionOrFunction = isActionOrFunction;
    }

    public ComponentBuilder Prop(
        string name,
        PropKind kind = PropKind.Any,
        bool required = false,
        bool bindable = false,
        string[]? enumValues = null,
        OpenUIValue? defaultValue = null)
    {
        var schemaObj = new JsonObject();
        string? jsonType = kind switch
        {
            PropKind.String => "string",
            PropKind.Number => "number",
            PropKind.Boolean => "boolean",
            PropKind.Array => "array",
            PropKind.ComponentArray => "array",
            PropKind.Object => "object",
            _ => null
        };

        if (jsonType != null) schemaObj["type"] = jsonType;
        if (enumValues is { Length: > 0 })
        {
            var arr = new JsonArray();
            foreach (var ev in enumValues) arr.Add(ev);
            schemaObj["enum"] = arr;
        }
        if (defaultValue != null && defaultValue is not OpenUINull)
        {
            schemaObj["default"] = defaultValue.ToJsonNode();
        }
        if (kind == PropKind.ComponentArray)
        {
            schemaObj["items"] = new JsonObject { ["$ref"] = "#/$defs/__Component" };
        }

        using var doc = JsonDocument.Parse(schemaObj.ToJsonString());
        var schemaEl = doc.RootElement.Clone();

        JsonElement? arrItemSchema = null;
        if (kind == PropKind.ComponentArray && schemaEl.TryGetProperty("items", out var itemsEl))
        {
            arrItemSchema = itemsEl.Clone();
        }

        _props.Add(new PropSpec
        {
            Name = name,
            Schema = schemaEl,
            IsRequired = required,
            IsBindable = bindable,
            IsActionPosition = kind == PropKind.Action,
            DefaultValue = defaultValue,
            EnumValues = enumValues,
            JsonType = jsonType,
            IsComponentOnly = kind == PropKind.Component,
            IsComponentArray = kind == PropKind.ComponentArray,
            ArrayItemSchema = arrItemSchema,
            ArrayItemIsComponentOnly = kind == PropKind.ComponentArray
        });

        var typeText = kind switch
        {
            PropKind.String => "string",
            PropKind.Number => "number",
            PropKind.Boolean => "boolean",
            PropKind.Array => "any[]",
            PropKind.Object => "object",
            PropKind.Component => "Component",
            PropKind.ComponentArray => "Component[]",
            PropKind.Action => "ActionExpression",
            _ => "any"
        };
        if (bindable) typeText = $"$binding<{typeText}>";
        _sigParts.Add($"{name}{(required ? "" : "?")}: {typeText}");

        return this;
    }

    internal IReadOnlyList<PropSpec> BuildProps() => _props;

    internal string BuildSignature()
    {
        var prefix = _isActionOrFunction ? "@" : "";
        return $"{prefix}{_name}({string.Join(", ", _sigParts)})";
    }
}
