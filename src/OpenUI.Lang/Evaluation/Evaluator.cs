using System.Text.Json;
using System.Text.Json.Nodes;
using OpenUI.Lang.Parsing;
using OpenUI.Lang.Schema;
using OpenUI.Lang.Values;

namespace OpenUI.Lang.Evaluation;

public sealed class EvaluationResult
{
    public OpenUIComponent? Root { get; init; }
    public required List<OpenUIError> Errors { get; init; }
    public required List<string> Unresolved { get; init; }
    public required List<string> Orphans { get; init; }
    public bool Incomplete { get; init; }
    public required Dictionary<string, OpenUIValue> StateDefaults { get; init; }
    public required Dictionary<string, StatementNode> Statements { get; init; }

    public JsonObject ToConformanceJson(List<string>? mergedStatementNames = null)
    {
        var errArr = new JsonArray();
        foreach (var e in Errors) errArr.Add(e.ToSummaryJsonObject());

        var unresArr = new JsonArray();
        foreach (var u in Unresolved) unresArr.Add(u);

        var orphArr = new JsonArray();
        foreach (var o in Orphans) orphArr.Add(o);

        var obj = new JsonObject
        {
            ["root"] = Root?.ToJsonNode(),
            ["errors"] = errArr,
            ["unresolved"] = unresArr,
            ["orphans"] = orphArr,
            ["incomplete"] = Incomplete
        };

        if (mergedStatementNames != null)
        {
            var stArr = new JsonArray();
            foreach (var n in mergedStatementNames) stArr.Add(n);
            obj["statements"] = stArr;
        }

        return obj;
    }
}

public sealed class Evaluator
{
    private static readonly HashSet<string> BuiltinActions = new(StringComparer.Ordinal)
    {
        "Set", "Reset", "Run", "ToAssistant", "OpenUrl"
    };

    private readonly LibrarySpec _library;
    private readonly Dictionary<string, Func<IReadOnlyList<OpenUIValue>, OpenUIValue>> _customFunctions;

    public Evaluator(LibrarySpec library, Dictionary<string, Func<IReadOnlyList<OpenUIValue>, OpenUIValue>>? customFunctions = null)
    {
        _library = library;
        _customFunctions = customFunctions ?? new Dictionary<string, Func<IReadOnlyList<OpenUIValue>, OpenUIValue>>(StringComparer.Ordinal);
    }

    public EvaluationResult Evaluate(
        ParseProgramResult parsed,
        bool isStreaming = false,
        IReadOnlyDictionary<string, OpenUIValue>? stateOverrides = null,
        IReadOnlyDictionary<string, OpenUIValue>? queryResults = null,
        IReadOnlyDictionary<string, OpenUIValue>? mutationResults = null)
    {
        var errors = new List<OpenUIError>();
        var unresolved = new HashSet<string>(StringComparer.Ordinal);

        if (parsed.Statements.Count == 0)
        {
            if (parsed.HadText && !isStreaming)
            {
                errors.Add(new OpenUIError("parser", "parse-failed", null, null, null, "No statements could be read"));
            }
            return new EvaluationResult
            {
                Root = null,
                Errors = errors,
                Unresolved = new List<string>(),
                Orphans = new List<string>(),
                Incomplete = parsed.Incomplete,
                StateDefaults = new Dictionary<string, OpenUIValue>(),
                Statements = new Dictionary<string, StatementNode>()
            };
        }

        // Duplicate names: later wins
        var stmtMap = new Dictionary<string, StatementNode>(StringComparer.Ordinal);
        var stmtOrder = new List<string>();
        foreach (var st in parsed.Statements)
        {
            if (!stmtMap.ContainsKey(st.Name)) stmtOrder.Add(st.Name);
            stmtMap[st.Name] = st;
        }

        // Initialize state defaults in declaration order (Section 5.1)
        var stateStore = new Dictionary<string, OpenUIValue>(StringComparer.Ordinal);
        var stateDefaults = new Dictionary<string, OpenUIValue>(StringComparer.Ordinal);
        if (stateOverrides != null)
        {
            foreach (var kv in stateOverrides) stateStore[kv.Key] = kv.Value;
        }

        // Auto-declare any referenced $name with null
        foreach (var st in stmtMap.Values)
        {
            CollectStateNames(st.Value, stateDefaults);
        }
        foreach (var k in stateDefaults.Keys.ToList())
        {
            if (!stateStore.ContainsKey(k)) stateStore[k] = OpenUIValue.Null;
        }

        // Evaluate state declarations in order
        var stateEvalCtx = new EvalContext(
            stmtMap, stateStore, queryResults, mutationResults,
            errors, unresolved, isStreaming, inStateDefault: true);

        foreach (var name in stmtOrder)
        {
            var st = stmtMap[name];
            if (st.Kind == StatementKind.State)
            {
                var defVal = EvalExpr(st.Value, stateEvalCtx, st.Name, isValuePos: false, new HashSet<string>(StringComparer.Ordinal));
                stateDefaults[st.Name] = defVal;
                if (stateOverrides == null || !stateOverrides.ContainsKey(st.Name))
                {
                    stateStore[st.Name] = defVal;
                }
            }
        }

        // Entry resolution (Section 2.2)
        string? entryName = null;
        var hasRootStmt = stmtMap.TryGetValue("root", out var rootStmt);
        if (hasRootStmt)
        {
            entryName = "root";
        }
        else if (!string.IsNullOrEmpty(_library.Root))
        {
            foreach (var name in stmtOrder)
            {
                var st = stmtMap[name];
                if (st.Kind == StatementKind.Value && st.Value is CallExpr c && !c.IsFunction && c.Name == _library.Root)
                {
                    entryName = name;
                    if (!isStreaming)
                    {
                        errors.Add(new OpenUIError("parser", "no-root", null, null, null,
                            "No root statement; using fallback entry", Severity: "warning"));
                    }
                    break;
                }
            }
        }

        if (entryName == null)
        {
            if (!isStreaming)
            {
                errors.Add(new OpenUIError("parser", "no-root", null, null, null, "No usable entry statement"));
            }
            return new EvaluationResult
            {
                Root = null,
                Errors = errors,
                Unresolved = unresolved.ToList(),
                Orphans = new List<string>(),
                Incomplete = parsed.Incomplete,
                StateDefaults = stateDefaults,
                Statements = stmtMap
            };
        }

        var evalCtx = new EvalContext(
            stmtMap, stateStore, queryResults, mutationResults,
            errors, unresolved, isStreaming, inStateDefault: false);

        var entryVal = EvalStatement(entryName, evalCtx, new HashSet<string>(StringComparer.Ordinal));
        var rootComp = entryVal as OpenUIComponent;

        if (rootComp == null && !isStreaming)
        {
            // Remove any duplicate no-root if already added
            if (!errors.Any(e => e.Code == "no-root"))
            {
                errors.Add(new OpenUIError(hasRootStmt ? "runtime" : "parser", "no-root", null, null, null,
                    "Entry did not evaluate to a component"));
            }
        }

        // Orphans (Section 2.3): value statements not reachable from entry or query/mutation args
        var reachable = new HashSet<string>(StringComparer.Ordinal) { entryName };
        var queue = new Queue<string>();
        queue.Enqueue(entryName);

        foreach (var st in stmtMap.Values)
        {
            if (st.Kind is StatementKind.Query or StatementKind.Mutation)
            {
                if (reachable.Add(st.Name)) queue.Enqueue(st.Name);
            }
        }

        while (queue.Count > 0)
        {
            var curr = queue.Dequeue();
            if (!stmtMap.TryGetValue(curr, out var st)) continue;
            foreach (var r in StatementMerger.CollectReferences(st.Value))
            {
                if (stmtMap.ContainsKey(r) && reachable.Add(r))
                {
                    queue.Enqueue(r);
                }
            }
        }

        var orphans = new List<string>();
        foreach (var name in stmtOrder)
        {
            var st = stmtMap[name];
            if (st.Kind == StatementKind.Value && !reachable.Contains(name))
            {
                orphans.Add(name);
            }
        }

        return new EvaluationResult
        {
            Root = rootComp,
            Errors = errors,
            Unresolved = unresolved.ToList(),
            Orphans = orphans,
            Incomplete = parsed.Incomplete,
            StateDefaults = stateDefaults,
            Statements = stmtMap
        };
    }

    private OpenUIValue EvalStatement(string name, EvalContext ctx, HashSet<string> stack)
    {
        if (!ctx.Statements.TryGetValue(name, out var st))
        {
            ctx.Unresolved.Add(name);
            return OpenUIValue.Null;
        }

        if (st.Kind == StatementKind.Query)
        {
            if (ctx.InStateDefault) return OpenUIValue.Null;
            if (ctx.QueryResults != null && ctx.QueryResults.TryGetValue(name, out var qRes))
                return qRes;
            if (st.Value is CallExpr qCall && qCall.Arguments.Count >= 3)
                return EvalExpr(qCall.Arguments[2], ctx, name, isValuePos: false, stack);
            return OpenUIValue.Null;
        }

        if (st.Kind == StatementKind.Mutation)
        {
            if (ctx.InStateDefault) return OpenUIValue.Null;
            if (ctx.MutationResults != null && ctx.MutationResults.TryGetValue(name, out var mRes))
                return mRes;
            return new OpenUIObject(new Dictionary<string, OpenUIValue>
            {
                ["status"] = new OpenUIString("idle"),
                ["data"] = OpenUIValue.Null,
                ["error"] = OpenUIValue.Null
            });
        }

        if (st.Kind == StatementKind.State)
        {
            return ctx.StateStore.TryGetValue(name, out var sv) ? sv : OpenUIValue.Null;
        }

        if (!stack.Add(name))
        {
            ctx.Unresolved.Add(name);
            return OpenUIValue.Null;
        }

        var val = EvalExpr(st.Value, ctx, name, isValuePos: true, stack);
        stack.Remove(name);
        return val;
    }

    /// <summary>
    /// Evaluates a single expression in the context of a parsed program and runtime stores.
    /// </summary>
    public OpenUIValue EvaluateExpression(
        ExprNode expr,
        ParseProgramResult program,
        IReadOnlyDictionary<string, OpenUIValue>? stateOverrides = null,
        IReadOnlyDictionary<string, OpenUIValue>? queryResults = null,
        IReadOnlyDictionary<string, OpenUIValue>? mutationResults = null)
    {
        var stmtMap = new Dictionary<string, StatementNode>(StringComparer.Ordinal);
        foreach (var st in program.Statements) stmtMap[st.Name] = st;

        var stateStore = new Dictionary<string, OpenUIValue>(StringComparer.Ordinal);
        if (stateOverrides != null)
        {
            foreach (var kv in stateOverrides) stateStore[kv.Key] = kv.Value;
        }

        var errors = new List<OpenUIError>();
        var unresolved = new HashSet<string>(StringComparer.Ordinal);
        var ctx = new EvalContext(
            stmtMap, stateStore, queryResults, mutationResults,
            errors, unresolved, isStreaming: false, inStateDefault: false);

        return EvalExpr(expr, ctx, "__expr", isValuePos: true, new HashSet<string>(StringComparer.Ordinal));
    }

    private OpenUIValue EvalExpr(
        ExprNode expr,
        EvalContext ctx,
        string stmtId,
        bool isValuePos,
        HashSet<string> stack,
        Dictionary<string, OpenUIValue>? locals = null)
    {
        switch (expr)
        {
            case NullLiteralExpr:
                return OpenUIValue.Null;
            case BoolLiteralExpr b:
                return OpenUIBool.From(b.Value);
            case NumberLiteralExpr n:
                return new OpenUINumber(n.Value);
            case StringLiteralExpr s:
                return new OpenUIString(s.Value);

            case ReferenceExpr r:
                if (locals != null && locals.TryGetValue(r.Name, out var localVal))
                    return localVal;
                if (r.Name.StartsWith('$'))
                    return ctx.StateStore.TryGetValue(r.Name, out var sv) ? sv : OpenUIValue.Null;
                return EvalStatement(r.Name, ctx, stack);

            case BindingAssignExpr ba:
                var bVal = EvalExpr(ba.Value, ctx, stmtId, isValuePos: false, stack, locals);
                ctx.StateStore[ba.StateName] = bVal;
                return bVal;

            case ArrayExpr a:
                {
                    var items = new List<OpenUIValue>();
                    foreach (var el in a.Elements)
                    {
                        var ev = EvalArrayElement(el, ctx, stmtId, isValuePos: true, stack, locals, out var drop);
                        if (!drop) items.Add(ev);
                    }
                    return new OpenUIArray(items);
                }

            case ObjectExpr o:
                {
                    var dict = new Dictionary<string, OpenUIValue>(StringComparer.Ordinal);
                    foreach (var e in o.Entries)
                    {
                        dict[e.Key] = EvalExpr(e.Value, ctx, stmtId, isValuePos: false, stack, locals);
                    }
                    return new OpenUIObject(dict);
                }

            case UnaryExpr u:
                {
                    var opVal = EvalExpr(u.Operand, ctx, stmtId, isValuePos: false, stack, locals);
                    if (u.Op == "!") return OpenUIBool.From(!opVal.ToBoolean());
                    if (u.Op == "-")
                    {
                        var num = -opVal.ToNumber();
                        return new OpenUINumber(num == 0 ? 0 : num);
                    }
                    return OpenUIValue.Null;
                }

            case BinaryExpr bin:
                return EvalBinary(bin, ctx, stmtId, stack, locals);

            case TernaryExpr ter:
                {
                    var cond = EvalExpr(ter.Condition, ctx, stmtId, isValuePos: false, stack, locals);
                    return cond.ToBoolean()
                        ? EvalExpr(ter.TrueBranch, ctx, stmtId, isValuePos, stack, locals)
                        : EvalExpr(ter.FalseBranch, ctx, stmtId, isValuePos, stack, locals);
                }

            case MemberAccessExpr mem:
                {
                    var target = EvalExpr(mem.Target, ctx, stmtId, isValuePos: false, stack, locals);
                    return EvalMember(target, mem.Field);
                }

            case IndexAccessExpr idx:
                {
                    var target = EvalExpr(idx.Target, ctx, stmtId, isValuePos: false, stack, locals);
                    var index = EvalExpr(idx.Index, ctx, stmtId, isValuePos: false, stack, locals);
                    return EvalIndex(target, index);
                }

            case CallExpr call:
                return EvalCall(call, ctx, stmtId, isValuePos, stack, locals);

            default:
                return OpenUIValue.Null;
        }
    }

    private OpenUIValue EvalArrayElement(
        ExprNode el,
        EvalContext ctx,
        string stmtId,
        bool isValuePos,
        HashSet<string> stack,
        Dictionary<string, OpenUIValue>? locals,
        out bool drop)
    {
        drop = false;
        if (el is ReferenceExpr r && !r.Name.StartsWith('$') && (locals == null || !locals.ContainsKey(r.Name)))
        {
            if (!ctx.Statements.ContainsKey(r.Name) || stack.Contains(r.Name))
            {
                ctx.Unresolved.Add(r.Name);
                drop = true;
                return OpenUIValue.Null;
            }
        }
        var val = EvalExpr(el, ctx, stmtId, isValuePos, stack, locals);
        if (val is OpenUINull && el is not NullLiteralExpr)
        {
            if (el is CallExpr c && !c.IsFunction && c.Name != "Action")
            {
                drop = true;
            }
            else if (el is ReferenceExpr r2 && !r2.Name.StartsWith('$')
                     && ctx.Statements.TryGetValue(r2.Name, out var refStmt)
                     && refStmt.Value is CallExpr rc && !rc.IsFunction && rc.Name != "Action")
            {
                drop = true;
            }
        }
        return val;
    }

    private OpenUIValue EvalBinary(
        BinaryExpr bin,
        EvalContext ctx,
        string stmtId,
        HashSet<string> stack,
        Dictionary<string, OpenUIValue>? locals)
    {
        if (bin.Op == "&&")
        {
            var l = EvalExpr(bin.Left, ctx, stmtId, isValuePos: false, stack, locals);
            return !l.ToBoolean() ? l : EvalExpr(bin.Right, ctx, stmtId, isValuePos: false, stack, locals);
        }
        if (bin.Op == "||")
        {
            var l = EvalExpr(bin.Left, ctx, stmtId, isValuePos: false, stack, locals);
            return l.ToBoolean() ? l : EvalExpr(bin.Right, ctx, stmtId, isValuePos: false, stack, locals);
        }

        var left = EvalExpr(bin.Left, ctx, stmtId, isValuePos: false, stack, locals);
        var right = EvalExpr(bin.Right, ctx, stmtId, isValuePos: false, stack, locals);

        return bin.Op switch
        {
            "+" => (left is OpenUIString || right is OpenUIString)
                ? new OpenUIString(left.ToDisplayString() + right.ToDisplayString())
                : new OpenUINumber(left.ToNumber() + right.ToNumber()),
            "-" => new OpenUINumber(left.ToNumber() - right.ToNumber()),
            "*" => new OpenUINumber(left.ToNumber() * right.ToNumber()),
            "/" => right.ToNumber() == 0 ? new OpenUINumber(0) : new OpenUINumber(left.ToNumber() / right.ToNumber()),
            "%" => right.ToNumber() == 0 ? new OpenUINumber(0) : new OpenUINumber(left.ToNumber() % right.ToNumber()),
            "==" => OpenUIBool.From(OpenUIValue.IsLooselyEqual(left, right)),
            "!=" => OpenUIBool.From(!OpenUIValue.IsLooselyEqual(left, right)),
            ">" => OpenUIBool.From(left.ToNumber() > right.ToNumber()),
            "<" => OpenUIBool.From(left.ToNumber() < right.ToNumber()),
            ">=" => OpenUIBool.From(left.ToNumber() >= right.ToNumber()),
            "<=" => OpenUIBool.From(left.ToNumber() <= right.ToNumber()),
            _ => OpenUIValue.Null
        };
    }

    private static OpenUIValue EvalMember(OpenUIValue target, string field)
    {
        if (target is OpenUINull || target is OpenUIComponent) return OpenUIValue.Null;
        if (target is OpenUIArray arr)
        {
            if (field == "length") return new OpenUINumber(arr.Items.Count);
            var plucked = new List<OpenUIValue>(arr.Items.Count);
            foreach (var item in arr.Items)
            {
                if (item is OpenUIObject obj && obj.Properties.TryGetValue(field, out var v))
                    plucked.Add(v);
                else if (item is OpenUIArray innerArr && int.TryParse(field, out var numIdx) && numIdx >= 0 && numIdx < innerArr.Items.Count)
                    plucked.Add(innerArr.Items[numIdx]);
                else
                    plucked.Add(OpenUIValue.Null);
            }
            return new OpenUIArray(plucked);
        }
        if (target is OpenUIObject o)
        {
            return o.Properties.TryGetValue(field, out var v) ? v : OpenUIValue.Null;
        }
        return OpenUIValue.Null;
    }

    private static OpenUIValue EvalIndex(OpenUIValue target, OpenUIValue index)
    {
        if (target is OpenUINull || index is OpenUINull) return OpenUIValue.Null;
        if (target is OpenUIArray arr)
        {
            var idx = (int)index.ToNumber();
            return idx >= 0 && idx < arr.Items.Count ? arr.Items[idx] : OpenUIValue.Null;
        }
        if (target is OpenUIObject o)
        {
            var key = index.ToDisplayString();
            return o.Properties.TryGetValue(key, out var v) ? v : OpenUIValue.Null;
        }
        return OpenUIValue.Null;
    }

    private OpenUIValue EvalCall(
        CallExpr call,
        EvalContext ctx,
        string stmtId,
        bool isValuePos,
        HashSet<string> stack,
        Dictionary<string, OpenUIValue>? locals)
    {
        // Action([...]) form (works with or without @)
        if (call.Name == "Action")
        {
            return EvalActionWrapper(call, ctx, stmtId, stack, locals);
        }

        // Inline Query / Mutation
        if (!call.IsFunction && (call.Name == "Query" || call.Name == "Mutation"))
        {
            if (isValuePos)
            {
                ctx.Errors.Add(new OpenUIError("parser", "inline-reserved", stmtId, null, null,
                    $"{call.Name} cannot be used inline"));
            }
            return OpenUIValue.Null;
        }

        if (call.IsFunction)
        {
            return EvalAtCall(call, ctx, stmtId, stack, locals);
        }

        // Component call
        if (!_library.Components.TryGetValue(call.Name, out var compSpec))
        {
            ctx.Errors.Add(new OpenUIError("parser", "unknown-component", stmtId, call.Name, null,
                $"Unknown component \"{call.Name}\"",
                $"Available: {string.Join(", ", _library.Components.Keys)}"));
            return OpenUIValue.Null;
        }

        return EvalComponentCall(call, compSpec, ctx, stmtId, stack, locals);
    }

    private OpenUIValue EvalAtCall(
        CallExpr call,
        EvalContext ctx,
        string stmtId,
        HashSet<string> stack,
        Dictionary<string, OpenUIValue>? locals)
    {
        // Built-in actions
        if (BuiltinActions.Contains(call.Name))
        {
            var actionCall = BuildSingleActionCall(call, ctx, stmtId, stack, locals);
            return actionCall == null ? OpenUIValue.Null : new OpenUIActionList(new[] { actionCall });
        }

        // Custom actions from library
        if (_library.Actions.TryGetValue(call.Name, out var actSpec))
        {
            var actionCall = BuildCustomActionCall(call, actSpec, ctx, stmtId, stack, locals);
            return actionCall == null ? OpenUIValue.Null : new OpenUIActionList(new[] { actionCall });
        }

        // @Each(array, varName, template)
        if (call.Name == "Each")
        {
            if (call.Arguments.Count < 3) return new OpenUIArray(Array.Empty<OpenUIValue>());
            var arrVal = EvalExpr(call.Arguments[0], ctx, stmtId, isValuePos: false, stack, locals);
            if (arrVal is not OpenUIArray arr) return new OpenUIArray(Array.Empty<OpenUIValue>());
            var varName = EvalExpr(call.Arguments[1], ctx, stmtId, isValuePos: false, stack, locals).ToDisplayString();
            var template = call.Arguments[2];
            var results = new List<OpenUIValue>(arr.Items.Count);
            foreach (var item in arr.Items)
            {
                var innerLocals = locals != null
                    ? new Dictionary<string, OpenUIValue>(locals, StringComparer.Ordinal)
                    : new Dictionary<string, OpenUIValue>(StringComparer.Ordinal);
                innerLocals[varName] = item;
                results.Add(EvalExpr(template, ctx, stmtId, isValuePos: true, stack, innerLocals));
            }
            return new OpenUIArray(results);
        }

        // Built-in functions
        if (BuiltinFunctions.Names.Contains(call.Name))
        {
            var evalArgs = call.Arguments.Select(a => EvalExpr(a, ctx, stmtId, isValuePos: false, stack, locals)).ToList();
            return BuiltinFunctions.Evaluate(call.Name, evalArgs);
        }

        // Custom functions
        if (_library.Functions.TryGetValue(call.Name, out var fnSpec))
        {
            if (ctx.InStateDefault) return OpenUIValue.Null;
            return EvalCustomFunction(call, fnSpec, ctx, stmtId, stack, locals);
        }

        ctx.Errors.Add(new OpenUIError("parser", "unknown-function", stmtId, null, null,
            $"Unknown function \"@{call.Name}\""));
        return OpenUIValue.Null;
    }

    private OpenUIValue EvalCustomFunction(
        CallExpr call,
        FunctionSpec fnSpec,
        EvalContext ctx,
        string stmtId,
        HashSet<string> stack,
        Dictionary<string, OpenUIValue>? locals)
    {
        if (call.Arguments.Count > fnSpec.Params.Count)
        {
            ctx.Errors.Add(new OpenUIError("parser", "excess-args", stmtId, "@" + fnSpec.Name, null,
                $"Too many arguments for @{fnSpec.Name}", fnSpec.Hint));
        }

        var args = new List<OpenUIValue>();
        for (var i = 0; i < fnSpec.Params.Count; i++)
        {
            var p = fnSpec.Params[i];
            var hasArg = i < call.Arguments.Count;
            var rawExpr = hasArg ? call.Arguments[i] : null;
            var val = hasArg ? EvalExpr(rawExpr!, ctx, stmtId, isValuePos: false, stack, locals) : OpenUIValue.Null;

            if (!hasArg || val is OpenUINull)
            {
                if (p.DefaultValue != null)
                {
                    args.Add(p.DefaultValue);
                    continue;
                }
                if (p.IsRequired)
                {
                    var isLiteralMissing = !hasArg || rawExpr is NullLiteralExpr;
                    if (isLiteralMissing)
                    {
                        ctx.Errors.Add(new OpenUIError("parser", hasArg ? "null-required" : "missing-required",
                            stmtId, "@" + fnSpec.Name, "/" + p.Name, $"Missing required parameter {p.Name}", fnSpec.Hint));
                    }
                    return OpenUIValue.Null;
                }
                args.Add(OpenUIValue.Null);
                continue;
            }

            if (!MatchesType(val, p, ctx.IsStreaming))
            {
                var isLit = IsLiteralExpr(rawExpr!);
                if (isLit)
                {
                    ctx.Errors.Add(new OpenUIError("parser", "type-mismatch", stmtId, "@" + fnSpec.Name, "/" + p.Name,
                        $"Type mismatch for {p.Name}", fnSpec.Hint));
                }
                else if (!ctx.IsStreaming)
                {
                    ctx.Errors.Add(new OpenUIError("runtime", "runtime-error", stmtId, "@" + fnSpec.Name, "/" + p.Name,
                        $"Runtime type mismatch for {p.Name}", fnSpec.Hint));
                }

                if (p.DefaultValue != null) { args.Add(p.DefaultValue); continue; }
                if (p.IsRequired) return OpenUIValue.Null;
                args.Add(OpenUIValue.Null);
                continue;
            }

            args.Add(val);
        }

        if (_customFunctions.TryGetValue(fnSpec.Name, out var impl))
        {
            try
            {
                return impl(args);
            }
            catch (Exception ex)
            {
                ctx.Errors.Add(new OpenUIError("runtime", "runtime-error", stmtId, "@" + fnSpec.Name, null, ex.Message));
                return OpenUIValue.Null;
            }
        }
        return OpenUIValue.Null;
    }

    private OpenUIValue EvalActionWrapper(
        CallExpr call,
        EvalContext ctx,
        string stmtId,
        HashSet<string> stack,
        Dictionary<string, OpenUIValue>? locals)
    {
        var actions = new List<ActionCall>();
        if (call.Arguments.Count > 0 && call.Arguments[0] is ArrayExpr arrExpr)
        {
            foreach (var item in arrExpr.Elements)
            {
                var ev = EvalExpr(item, ctx, stmtId, isValuePos: false, stack, locals);
                if (ev is OpenUIActionList al) actions.AddRange(al.Actions);
            }
        }
        return new OpenUIActionList(actions);
    }

    private ActionCall? BuildSingleActionCall(
        CallExpr call,
        EvalContext ctx,
        string stmtId,
        HashSet<string> stack,
        Dictionary<string, OpenUIValue>? locals)
    {
        switch (call.Name)
        {
            case "Set":
                {
                    var target = call.Arguments.Count > 0 && call.Arguments[0] is ReferenceExpr r ? r.Name : string.Empty;
                    var val = call.Arguments.Count > 1
                        ? EvalExpr(call.Arguments[1], ctx, stmtId, isValuePos: false, stack, locals)
                        : OpenUIValue.Null;
                    return new ActionCall("Set", new OpenUIValue[] { new OpenUIString(target), val }, target);
                }
            case "Reset":
                {
                    var targets = new List<OpenUIValue>();
                    foreach (var a in call.Arguments)
                    {
                        if (a is ReferenceExpr r) targets.Add(new OpenUIString(r.Name));
                    }
                    return new ActionCall("Reset", targets);
                }
            case "Run":
                {
                    var target = call.Arguments.Count > 0 && call.Arguments[0] is ReferenceExpr r ? r.Name : string.Empty;
                    return new ActionCall("Run", new OpenUIValue[] { new OpenUIString(target) }, target);
                }
            case "ToAssistant":
                {
                    var args = new List<OpenUIValue>();
                    if (call.Arguments.Count > 0)
                        args.Add(EvalExpr(call.Arguments[0], ctx, stmtId, isValuePos: false, stack, locals));
                    if (call.Arguments.Count > 1)
                    {
                        var ctxVal = EvalExpr(call.Arguments[1], ctx, stmtId, isValuePos: false, stack, locals);
                        if (ctxVal is not OpenUINull) args.Add(ctxVal);
                    }
                    return new ActionCall("ToAssistant", args);
                }
            case "OpenUrl":
                {
                    var url = call.Arguments.Count > 0
                        ? EvalExpr(call.Arguments[0], ctx, stmtId, isValuePos: false, stack, locals)
                        : OpenUIValue.Null;
                    return new ActionCall("OpenUrl", new[] { url });
                }
            default:
                return null;
        }
    }

    private ActionCall? BuildCustomActionCall(
        CallExpr call,
        ActionSpec actSpec,
        EvalContext ctx,
        string stmtId,
        HashSet<string> stack,
        Dictionary<string, OpenUIValue>? locals)
    {
        if (call.Arguments.Count > actSpec.Params.Count)
        {
            ctx.Errors.Add(new OpenUIError("parser", "excess-args", stmtId, "@" + actSpec.Name, null,
                $"Too many arguments for @{actSpec.Name}", actSpec.Hint));
        }

        var args = new List<OpenUIValue>();
        var valid = true;
        for (var i = 0; i < actSpec.Params.Count; i++)
        {
            var p = actSpec.Params[i];
            var hasArg = i < call.Arguments.Count;
            var rawExpr = hasArg ? call.Arguments[i] : null;
            var val = hasArg ? EvalExpr(rawExpr!, ctx, stmtId, isValuePos: false, stack, locals) : OpenUIValue.Null;

            if (!hasArg || val is OpenUINull)
            {
                if (p.DefaultValue != null) { args.Add(p.DefaultValue); continue; }
                if (p.IsRequired)
                {
                    if (!hasArg || rawExpr is NullLiteralExpr)
                    {
                        ctx.Errors.Add(new OpenUIError("parser", hasArg ? "null-required" : "missing-required",
                            stmtId, "@" + actSpec.Name, "/" + p.Name, $"Missing required param {p.Name}", actSpec.Hint));
                    }
                    valid = false;
                    break;
                }
                args.Add(OpenUIValue.Null);
                continue;
            }

            if (!MatchesType(val, p, ctx.IsStreaming))
            {
                if (IsLiteralExpr(rawExpr!))
                {
                    ctx.Errors.Add(new OpenUIError("parser", "type-mismatch", stmtId, "@" + actSpec.Name, "/" + p.Name,
                        $"Type mismatch for {p.Name}", actSpec.Hint));
                }
                else if (!ctx.IsStreaming)
                {
                    ctx.Errors.Add(new OpenUIError("runtime", "runtime-error", stmtId, "@" + actSpec.Name, "/" + p.Name,
                        $"Runtime type mismatch for {p.Name}", actSpec.Hint));
                }
                valid = false;
                break;
            }
            args.Add(val);
        }

        return valid ? new ActionCall(actSpec.Name, args) : null;
    }

    private OpenUIValue EvalComponentCall(
        CallExpr call,
        ComponentSpec compSpec,
        EvalContext ctx,
        string stmtId,
        HashSet<string> stack,
        Dictionary<string, OpenUIValue>? locals)
    {
        if (call.Arguments.Count > compSpec.Props.Count)
        {
            ctx.Errors.Add(new OpenUIError("parser", "excess-args", stmtId, compSpec.Name, null,
                $"Too many arguments for {compSpec.Name}", compSpec.Hint));
        }

        var props = new Dictionary<string, OpenUIValue>(StringComparer.Ordinal);

        for (var i = 0; i < compSpec.Props.Count; i++)
        {
            var prop = compSpec.Props[i];
            var hasArg = i < call.Arguments.Count;
            var rawExpr = hasArg ? call.Arguments[i] : null;

            // Bindable prop: $state passed directly -> OpenUIBinding
            if (prop.IsBindable && rawExpr is ReferenceExpr refExpr && refExpr.Name.StartsWith('$'))
            {
                props[prop.Name] = new OpenUIBinding(refExpr.Name);
                continue;
            }

            if (!hasArg)
            {
                if (prop.DefaultValue != null)
                {
                    props[prop.Name] = prop.DefaultValue;
                    continue;
                }
                if (prop.IsRequired)
                {
                    ctx.Errors.Add(new OpenUIError("parser", "missing-required", stmtId, compSpec.Name, "/" + prop.Name,
                        $"missing required field \"/{prop.Name}\"", compSpec.Hint));
                    return OpenUIValue.Null;
                }
                continue;
            }

            // Check if rawExpr is an unresolved reference while streaming
            var isUnresolvedRef = rawExpr is ReferenceExpr r && !r.Name.StartsWith('$')
                && (locals == null || !locals.ContainsKey(r.Name))
                && (!ctx.Statements.ContainsKey(r.Name) || stack.Contains(r.Name));

            var val = EvalExpr(rawExpr!, ctx, stmtId, isValuePos: true, stack, locals);

            if (val is OpenUINull)
            {
                if (prop.DefaultValue != null)
                {
                    props[prop.Name] = prop.DefaultValue;
                    continue;
                }
                if (prop.IsRequired)
                {
                    if (!(ctx.IsStreaming && isUnresolvedRef))
                    {
                        ctx.Errors.Add(new OpenUIError("parser", "null-required", stmtId, compSpec.Name, "/" + prop.Name,
                            $"required field \"/{prop.Name}\" is null", compSpec.Hint));
                    }
                    return OpenUIValue.Null;
                }
                continue;
            }

            // Validate prop type
            if (!ValidateAndFilterPropValue(val, prop, compSpec, stmtId, ctx, out var cleaned))
            {
                if (prop.DefaultValue != null)
                {
                    props[prop.Name] = prop.DefaultValue;
                    continue;
                }
                if (prop.IsRequired) return OpenUIValue.Null;
                continue;
            }

            props[prop.Name] = cleaned;
        }

        return new OpenUIComponent(compSpec.Name, props, stmtId);
    }

    private static bool ValidateAndFilterPropValue(
        OpenUIValue val,
        PropSpec prop,
        ComponentSpec compSpec,
        string stmtId,
        EvalContext ctx,
        out OpenUIValue cleaned)
    {
        cleaned = val;

        if (prop.IsActionPosition)
        {
            if (val is OpenUIActionList or OpenUIArray) return true;
            ctx.Errors.Add(new OpenUIError("parser", "type-mismatch", stmtId, compSpec.Name, "/" + prop.Name,
                $"Expected action for {prop.Name}", compSpec.Hint));
            return false;
        }

        if (prop.IsComponentOnly)
        {
            if (val is OpenUIComponent c && (prop.AllowedComponentRefs == null || prop.AllowedComponentRefs.Contains(c.Type)))
                return true;
            ctx.Errors.Add(new OpenUIError("parser", "type-mismatch", stmtId, compSpec.Name, "/" + prop.Name,
                $"Expected component for {prop.Name}", compSpec.Hint));
            return false;
        }

        if (prop.JsonType == "array")
        {
            if (val is not OpenUIArray arr)
            {
                ctx.Errors.Add(new OpenUIError("parser", "type-mismatch", stmtId, compSpec.Name, "/" + prop.Name,
                    $"Expected array for {prop.Name}", compSpec.Hint));
                return false;
            }

            if (prop.ArrayItemIsComponentOnly)
            {
                var filtered = new List<OpenUIValue>();
                for (var idx = 0; idx < arr.Items.Count; idx++)
                {
                    var item = arr.Items[idx];
                    if (item is OpenUINull)
                    {
                        filtered.Add(item);
                        continue;
                    }
                    if (item is OpenUIComponent c && (prop.AllowedArrayComponentRefs == null || prop.AllowedArrayComponentRefs.Contains(c.Type)))
                    {
                        filtered.Add(item);
                    }
                    else
                    {
                        ctx.Errors.Add(new OpenUIError("parser", "type-mismatch", stmtId, compSpec.Name, $"/{prop.Name}/{idx}",
                            $"Invalid item in {prop.Name}", compSpec.Hint));
                    }
                }
                cleaned = new OpenUIArray(filtered);
            }
            return true;
        }

        if (!MatchesType(val, prop, ctx.IsStreaming))
        {
            ctx.Errors.Add(new OpenUIError("parser", "type-mismatch", stmtId, compSpec.Name, "/" + prop.Name,
                $"Type mismatch for {prop.Name}", compSpec.Hint));
            return false;
        }

        return true;
    }

    private static bool MatchesType(OpenUIValue val, PropSpec prop, bool isStreaming)
    {
        if (prop.EnumValues != null)
        {
            if (isStreaming) return val is OpenUIString;
            return val is OpenUIString s && prop.EnumValues.Contains(s.Value);
        }

        return prop.JsonType switch
        {
            "string" => val is OpenUIString,
            "number" or "integer" => val is OpenUINumber,
            "boolean" => val is OpenUIBool,
            "array" => val is OpenUIArray,
            "object" => val is OpenUIObject,
            _ => true
        };
    }

    private static bool IsLiteralExpr(ExprNode expr) => expr is NullLiteralExpr
        or BoolLiteralExpr or NumberLiteralExpr or StringLiteralExpr
        or ArrayExpr or ObjectExpr;

    private static void CollectStateNames(ExprNode expr, Dictionary<string, OpenUIValue> stateDefaults)
    {
        switch (expr)
        {
            case ReferenceExpr r when r.Name.StartsWith('$'):
                stateDefaults.TryAdd(r.Name, OpenUIValue.Null);
                break;
            case BindingAssignExpr ba:
                stateDefaults.TryAdd(ba.StateName, OpenUIValue.Null);
                CollectStateNames(ba.Value, stateDefaults);
                break;
            case ArrayExpr a:
                foreach (var el in a.Elements) CollectStateNames(el, stateDefaults);
                break;
            case ObjectExpr o:
                foreach (var e in o.Entries) CollectStateNames(e.Value, stateDefaults);
                break;
            case CallExpr c:
                foreach (var arg in c.Arguments) CollectStateNames(arg, stateDefaults);
                break;
            case MemberAccessExpr m:
                CollectStateNames(m.Target, stateDefaults);
                break;
            case IndexAccessExpr idx:
                CollectStateNames(idx.Target, stateDefaults);
                CollectStateNames(idx.Index, stateDefaults);
                break;
            case UnaryExpr u:
                CollectStateNames(u.Operand, stateDefaults);
                break;
            case BinaryExpr b:
                CollectStateNames(b.Left, stateDefaults);
                CollectStateNames(b.Right, stateDefaults);
                break;
            case TernaryExpr t:
                CollectStateNames(t.Condition, stateDefaults);
                CollectStateNames(t.TrueBranch, stateDefaults);
                CollectStateNames(t.FalseBranch, stateDefaults);
                break;
        }
    }

    private sealed class EvalContext
    {
        public Dictionary<string, StatementNode> Statements { get; }
        public Dictionary<string, OpenUIValue> StateStore { get; }
        public IReadOnlyDictionary<string, OpenUIValue>? QueryResults { get; }
        public IReadOnlyDictionary<string, OpenUIValue>? MutationResults { get; }
        public List<OpenUIError> Errors { get; }
        public HashSet<string> Unresolved { get; }
        public bool IsStreaming { get; }
        public bool InStateDefault { get; }

        public EvalContext(
            Dictionary<string, StatementNode> statements,
            Dictionary<string, OpenUIValue> stateStore,
            IReadOnlyDictionary<string, OpenUIValue>? queryResults,
            IReadOnlyDictionary<string, OpenUIValue>? mutationResults,
            List<OpenUIError> errors,
            HashSet<string> unresolved,
            bool isStreaming,
            bool inStateDefault)
        {
            Statements = statements;
            StateStore = stateStore;
            QueryResults = queryResults;
            MutationResults = mutationResults;
            Errors = errors;
            Unresolved = unresolved;
            IsStreaming = isStreaming;
            InStateDefault = inStateDefault;
        }
    }
}
