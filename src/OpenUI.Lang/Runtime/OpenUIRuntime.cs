using System.Text.Json.Nodes;
using OpenUI.Lang.Evaluation;
using OpenUI.Lang.Parsing;
using OpenUI.Lang.Schema;
using OpenUI.Lang.Values;

namespace OpenUI.Lang.Runtime;

public sealed record HostActionEvent(
    string Type,
    string HumanFriendlyMessage,
    JsonObject? Params,
    string? FormName,
    JsonObject FormState
);

public sealed record ToolCallRecord(string Tool, OpenUIValue Args);

public interface IToolProvider
{
    Task<OpenUIValue> InvokeAsync(string toolName, OpenUIValue args, CancellationToken ct = default);
}

public sealed class OpenUIRuntime
{
    private readonly LibrarySpec _library;
    private readonly Evaluator _evaluator;
    private StreamingParser _streamingParser = new();

    private readonly Dictionary<string, OpenUIValue> _stateStore = new(StringComparer.Ordinal);
    private readonly Dictionary<string, OpenUIValue> _stateDefaults = new(StringComparer.Ordinal);
    private readonly Dictionary<string, OpenUIValue> _queryResults = new(StringComparer.Ordinal);
    private readonly Dictionary<string, OpenUIValue> _mutationResults = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _lastQueryArgsJson = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (string? FormName, string Name, string ComponentType, string? BoundState, OpenUIObject? Rules)> _fieldIndex = new(StringComparer.Ordinal);
    private readonly Dictionary<string, OpenUIValue> _pageFields = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Dictionary<string, (OpenUIValue Value, string ComponentType)>> _formFields = new(StringComparer.Ordinal);

    private string _currentSource = string.Empty;
    private ParseProgramResult? _lastParse;
    private EvaluationResult? _lastEval;
    private bool _isStreaming;

    public IToolProvider? ToolProvider { get; set; }
    public List<HostActionEvent> EmittedEvents { get; } = new();
    public List<ToolCallRecord> ToolCalls { get; } = new();

    public event Action<EvaluationResult>? StateChanged;
    public event Action<HostActionEvent>? ActionEmitted;

    public IReadOnlyDictionary<string, OpenUIValue> StateStore => _stateStore;
    public EvaluationResult? CurrentResult => _lastEval;
    public string CurrentSource => _currentSource;

    public OpenUIRuntime(LibrarySpec library, Dictionary<string, Func<IReadOnlyList<OpenUIValue>, OpenUIValue>>? customFunctions = null)
    {
        _library = library;
        _evaluator = new Evaluator(library, customFunctions);
    }

    public EvaluationResult LoadProgram(string programText)
    {
        _isStreaming = false;
        _currentSource = programText;
        _lastParse = Parser.Parse(programText);
        return ReEvaluate(runQueries: true);
    }

    public EvaluationResult PushChunk(string chunk)
    {
        _isStreaming = true;
        _currentSource += chunk;
        _lastParse = _streamingParser.Push(chunk);
        return ReEvaluate(runQueries: false);
    }

    public EvaluationResult EndStream()
    {
        _isStreaming = false;
        _lastParse = _streamingParser.EndStream();
        return ReEvaluate(runQueries: true);
    }

    public EvaluationResult ApplyPatch(string patchText)
    {
        _isStreaming = false;
        _currentSource = StatementMerger.MergeStatements(_currentSource, patchText);
        _lastParse = Parser.Parse(_currentSource);
        return ReEvaluate(runQueries: true);
    }

    public void SetState(string stateName, OpenUIValue value)
    {
        _stateStore[stateName] = value;
        ReEvaluate(runQueries: true);
    }

    public OpenUIValue GetStateValue(string stateName)
    {
        return _stateStore.TryGetValue(stateName, out var v) ? v : OpenUIValue.Null;
    }

    public OpenUIValue? GetFormFieldValue(string? formName, string fieldName)
    {
        if (formName != null)
        {
            if (_formFields.TryGetValue(formName, out var dict) && dict.TryGetValue(fieldName, out var entry))
                return entry.Value;
            return null;
        }
        return _pageFields.TryGetValue(fieldName, out var pv) ? pv : null;
    }

    public void SetFieldValue(string? statementId, string? formName, string fieldName, string componentType, string? boundState, OpenUIValue value)
    {
        if (!string.IsNullOrEmpty(boundState))
        {
            _stateStore[boundState] = value;
        }
        if (formName != null)
        {
            if (!_formFields.TryGetValue(formName, out var formDict))
            {
                formDict = new Dictionary<string, (OpenUIValue, string)>(StringComparer.Ordinal);
                _formFields[formName] = formDict;
            }
            formDict[fieldName] = (value, componentType);
        }
        else if (!string.IsNullOrEmpty(fieldName))
        {
            _pageFields[fieldName] = value;
        }
        ReEvaluate(runQueries: true);
    }

    public void Reset()
    {
        _stateStore.Clear();
        _stateDefaults.Clear();
        _queryResults.Clear();
        _mutationResults.Clear();
        _lastQueryArgsJson.Clear();
        _fieldIndex.Clear();
        _pageFields.Clear();
        _formFields.Clear();
        EmittedEvents.Clear();
        ToolCalls.Clear();
        _currentSource = string.Empty;
        _lastParse = null;
        _lastEval = null;
        _isStreaming = false;
        _streamingParser = new StreamingParser();
    }

    public void SetUserFieldInput(string statementId, string value)
    {
        var val = new OpenUIString(value);
        if (_fieldIndex.TryGetValue(statementId, out var field))
        {
            if (!string.IsNullOrEmpty(field.BoundState))
            {
                _stateStore[field.BoundState] = val;
            }
            if (field.FormName != null)
            {
                if (!_formFields.TryGetValue(field.FormName, out var formDict))
                {
                    formDict = new Dictionary<string, (OpenUIValue, string)>(StringComparer.Ordinal);
                    _formFields[field.FormName] = formDict;
                }
                formDict[field.Name] = (val, field.ComponentType);
            }
            else
            {
                _pageFields[field.Name] = val;
            }
        }
        ReEvaluate(runQueries: true);
    }

    public async Task TriggerButtonAsync(string statementId)
    {
        if (_lastEval == null) return;
        var comp = FindComponentByStatementId(_lastEval.Root, statementId, currentForm: null, out var formName);
        if (comp == null) return;

        if (comp.Props.TryGetValue("action", out var actionVal) && actionVal is OpenUIActionList actionList)
        {
            await ExecuteActionsAsync(actionList.Actions, formName);
        }
        else if (comp.Props.TryGetValue("label", out var labelVal))
        {
            // Default button action: continue_conversation with label
            EmitHostEvent("continue_conversation", labelVal.ToDisplayString(), null, formName);
        }
    }

    public async Task ExecuteActionsAsync(IReadOnlyList<ActionCall> actions, string? formName)
    {
        foreach (var act in actions)
        {
            switch (act.Name)
            {
                case "Set":
                    if (act.Args.Count >= 2)
                    {
                        var target = act.Args[0].ToDisplayString();
                        _stateStore[target] = act.Args[1];
                        ReEvaluate(runQueries: false);
                    }
                    break;

                case "Reset":
                    foreach (var t in act.Args)
                    {
                        var name = t.ToDisplayString();
                        _stateStore[name] = _stateDefaults.TryGetValue(name, out var def) ? def : OpenUIValue.Null;
                    }
                    ReEvaluate(runQueries: false);
                    break;

                case "Run":
                    {
                        var target = act.Args.Count > 0 ? act.Args[0].ToDisplayString() : string.Empty;
                        if (_lastParse != null && _lastEval != null && _lastEval.Statements.TryGetValue(target, out var st))
                        {
                            if (st.Kind == StatementKind.Mutation)
                            {
                                var ok = await RunMutationAsync(st);
                                if (!ok) return; // Failed mutation stops remaining actions
                            }
                            else if (st.Kind == StatementKind.Query)
                            {
                                await RunQueryAsync(st);
                            }
                        }
                    }
                    break;

                case "ToAssistant":
                    {
                        var msg = act.Args.Count > 0 ? act.Args[0].ToDisplayString() : string.Empty;
                        JsonObject? pObj = null;
                        if (act.Args.Count > 1)
                        {
                            pObj = new JsonObject { ["context"] = act.Args[1].ToJsonNode() };
                        }
                        EmitHostEvent("continue_conversation", msg, pObj, formName);
                    }
                    break;

                case "OpenUrl":
                    {
                        var url = act.Args.Count > 0 ? act.Args[0].ToDisplayString() : string.Empty;
                        var pObj = new JsonObject { ["url"] = url };
                        EmitHostEvent("open_url", string.Empty, pObj, formName);
                    }
                    break;

                default:
                    // Custom action
                    {
                        JsonObject? pObj = null;
                        if (_library.Actions.TryGetValue(act.Name, out var actSpec))
                        {
                            pObj = new JsonObject();
                            for (var i = 0; i < actSpec.Params.Count && i < act.Args.Count; i++)
                            {
                                pObj[actSpec.Params[i].Name] = act.Args[i].ToJsonNode();
                            }
                        }
                        EmitHostEvent(act.Name, string.Empty, pObj, formName);
                    }
                    break;
            }
        }
        ReEvaluate(runQueries: true);
    }

    public async Task RunQueriesAsync()
    {
        if (_isStreaming || _lastEval == null || ToolProvider == null) return;

        foreach (var st in _lastEval.Statements.Values)
        {
            if (st.Kind == StatementKind.Query)
            {
                await RunQueryIfNeededAsync(st);
            }
        }
    }

    private EvaluationResult ReEvaluate(bool runQueries)
    {
        if (_lastParse == null)
        {
            return new EvaluationResult
            {
                Root = null,
                Errors = new List<OpenUIError>(),
                Unresolved = new List<string>(),
                Orphans = new List<string>(),
                Incomplete = false,
                StateDefaults = new Dictionary<string, OpenUIValue>(),
                Statements = new Dictionary<string, StatementNode>()
            };
        }

        var res = _evaluator.Evaluate(_lastParse, _isStreaming, _stateStore, _queryResults, _mutationResults);
        _lastEval = res;

        foreach (var kv in res.StateDefaults)
        {
            _stateDefaults[kv.Key] = kv.Value;
            if (!_stateStore.ContainsKey(kv.Key))
            {
                _stateStore[kv.Key] = kv.Value;
            }
        }

        _fieldIndex.Clear();
        if (res.Root != null)
        {
            IndexFields(res.Root, currentForm: null);
        }

        if (runQueries && !_isStreaming && ToolProvider != null)
        {
            RunQueriesAsync().GetAwaiter().GetResult();
            res = _evaluator.Evaluate(_lastParse, _isStreaming, _stateStore, _queryResults, _mutationResults);
            _lastEval = res;
        }

        StateChanged?.Invoke(res);
        return res;
    }

    private async Task RunQueryIfNeededAsync(StatementNode st)
    {
        if (st.Value is not CallExpr call || call.Arguments.Count < 2 || ToolProvider == null) return;
        var toolName = EvalQuickString(call.Arguments[0]);
        var argsVal = EvalQuickValue(call.Arguments[1]);
        var argsKey = toolName + ":" + (argsVal.ToJsonNode()?.ToJsonString() ?? "null");

        if (_lastQueryArgsJson.TryGetValue(st.Name, out var prevKey) && prevKey == argsKey)
            return;

        _lastQueryArgsJson[st.Name] = argsKey;
        await RunQueryAsync(st);
    }

    private async Task RunQueryAsync(StatementNode st)
    {
        if (st.Value is not CallExpr call || call.Arguments.Count < 2 || ToolProvider == null) return;
        var toolName = EvalQuickString(call.Arguments[0]);
        var argsVal = EvalQuickValue(call.Arguments[1]);
        RecordToolCall(toolName, argsVal);

        try
        {
            var result = await ToolProvider.InvokeAsync(toolName, argsVal);
            _queryResults[st.Name] = result;
        }
        catch
        {
            // Keep defaults or last good data
        }
    }

    private async Task<bool> RunMutationAsync(StatementNode st)
    {
        if (st.Value is not CallExpr call || call.Arguments.Count < 1 || ToolProvider == null) return false;

        if (_mutationResults.TryGetValue(st.Name, out var cur) && cur is OpenUIObject curObj
            && curObj.Properties.TryGetValue("status", out var statusVal) && statusVal.ToDisplayString() == "loading")
        {
            return false;
        }

        var toolName = EvalQuickString(call.Arguments[0]);
        var argsVal = call.Arguments.Count > 1 ? EvalQuickValue(call.Arguments[1]) : new OpenUIObject(new Dictionary<string, OpenUIValue>());
        RecordToolCall(toolName, argsVal);

        _mutationResults[st.Name] = new OpenUIObject(new Dictionary<string, OpenUIValue>
        {
            ["status"] = new OpenUIString("loading"),
            ["data"] = OpenUIValue.Null,
            ["error"] = OpenUIValue.Null
        });

        try
        {
            var data = await ToolProvider.InvokeAsync(toolName, argsVal);
            _mutationResults[st.Name] = new OpenUIObject(new Dictionary<string, OpenUIValue>
            {
                ["status"] = new OpenUIString("success"),
                ["data"] = data,
                ["error"] = OpenUIValue.Null
            });
            return true;
        }
        catch (Exception ex)
        {
            _mutationResults[st.Name] = new OpenUIObject(new Dictionary<string, OpenUIValue>
            {
                ["status"] = new OpenUIString("error"),
                ["data"] = OpenUIValue.Null,
                ["error"] = new OpenUIString(ex.Message)
            });
            return false;
        }
    }

    private void RecordToolCall(string tool, OpenUIValue args)
    {
        if (ToolCalls.Count > 0)
        {
            var last = ToolCalls[^1];
            if (last.Tool == tool && last.Args.ToJsonNode()?.ToJsonString() == args.ToJsonNode()?.ToJsonString())
                return;
        }
        ToolCalls.Add(new ToolCallRecord(tool, args));
    }

    private string EvalQuickString(ExprNode expr)
    {
        if (expr is StringLiteralExpr s) return s.Value;
        return EvalQuickValue(expr).ToDisplayString();
    }

    private OpenUIValue EvalQuickValue(ExprNode expr)
    {
        if (_lastParse == null) return OpenUIValue.Null;
        // Evaluate expression in current runtime context using a synthetic wrapper
        var tempStmts = new List<StatementNode>(_lastParse.Statements)
        {
            new StatementNode("__eval_tmp", StatementKind.Value, expr, string.Empty)
        };
        var res = _evaluator.Evaluate(
            new ParseProgramResult { Statements = tempStmts, Incomplete = false, HadText = true },
            isStreaming: false,
            _stateStore,
            _queryResults,
            _mutationResults);

        // Quick direct evaluation for object/literal
        return expr switch
        {
            ObjectExpr o => new OpenUIObject(o.Entries.ToDictionary(e => e.Key, e => EvalQuickValue(e.Value))),
            ArrayExpr a => new OpenUIArray(a.Elements.Select(EvalQuickValue).ToList()),
            StringLiteralExpr s => new OpenUIString(s.Value),
            NumberLiteralExpr n => new OpenUINumber(n.Value),
            BoolLiteralExpr b => OpenUIBool.From(b.Value),
            NullLiteralExpr => OpenUIValue.Null,
            ReferenceExpr r when r.Name.StartsWith('$') => _stateStore.TryGetValue(r.Name, out var sv) ? sv : OpenUIValue.Null,
            _ => OpenUIValue.Null
        };
    }

    private void EmitHostEvent(string type, string humanFriendlyMessage, JsonObject? pObj, string? formName)
    {
        var formState = new JsonObject();
        if (formName != null)
        {
            var formObj = new JsonObject();
            if (_formFields.TryGetValue(formName, out var fields))
            {
                foreach (var kv in fields)
                {
                    formObj[kv.Key] = new JsonObject
                    {
                        ["value"] = kv.Value.Value.ToJsonNode(),
                        ["componentType"] = kv.Value.ComponentType
                    };
                }
            }
            formState[formName] = formObj;
        }
        else
        {
            foreach (var kv in _stateStore)
            {
                if (kv.Value is not OpenUINull)
                    formState[kv.Key] = kv.Value.ToJsonNode();
            }
            foreach (var kv in _pageFields)
            {
                formState[kv.Key] = new JsonObject
                {
                    ["value"] = kv.Value.ToJsonNode(),
                    ["componentType"] = "input"
                };
            }
        }

        var ev = new HostActionEvent(type, humanFriendlyMessage, pObj, formName, formState);
        EmittedEvents.Add(ev);
        ActionEmitted?.Invoke(ev);
    }

    private void IndexFields(OpenUIComponent comp, string? currentForm)
    {
        var nextForm = currentForm;
        if (comp.Type == "Form" && comp.Props.TryGetValue("name", out var fn))
        {
            nextForm = fn.ToDisplayString();
        }

        if ((comp.Type is "Input" or "Select" or "TextArea" or "Checkbox" or "Toggle") && comp.StatementId != null
            && comp.Props.TryGetValue("name", out var fieldName))
        {
            string? boundState = null;
            if (comp.Props.TryGetValue("value", out var valProp) && valProp is OpenUIBinding b)
            {
                boundState = b.StateName;
            }
            comp.Props.TryGetValue("rules", out var rulesVal);
            _fieldIndex[comp.StatementId] = (nextForm, fieldName.ToDisplayString(), comp.Type.ToLowerInvariant(), boundState, rulesVal as OpenUIObject);
        }

        foreach (var prop in comp.Props.Values)
        {
            if (prop is OpenUIComponent child) IndexFields(child, nextForm);
            else if (prop is OpenUIArray arr)
            {
                foreach (var item in arr.Items)
                {
                    if (item is OpenUIComponent ac) IndexFields(ac, nextForm);
                }
            }
        }
    }

    private static OpenUIComponent? FindComponentByStatementId(OpenUIComponent? root, string id, string? currentForm, out string? formName)
    {
        formName = currentForm;
        if (root == null) return null;

        var nextForm = currentForm;
        if (root.Type == "Form" && root.Props.TryGetValue("name", out var fn))
        {
            nextForm = fn.ToDisplayString();
        }

        if (root.StatementId == id)
        {
            formName = nextForm;
            return root;
        }

        foreach (var prop in root.Props.Values)
        {
            if (prop is OpenUIComponent child)
            {
                var found = FindComponentByStatementId(child, id, nextForm, out formName);
                if (found != null) return found;
            }
            else if (prop is OpenUIArray arr)
            {
                foreach (var item in arr.Items)
                {
                    if (item is OpenUIComponent ac)
                    {
                        var found = FindComponentByStatementId(ac, id, nextForm, out formName);
                        if (found != null) return found;
                    }
                }
            }
        }
        return null;
    }
}
