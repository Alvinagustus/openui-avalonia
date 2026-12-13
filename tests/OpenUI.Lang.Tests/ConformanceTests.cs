using System.Text.Json;
using System.Text.Json.Nodes;
using OpenUI.Lang.Evaluation;
using OpenUI.Lang.Parsing;
using OpenUI.Lang.Runtime;
using OpenUI.Lang.Schema;
using OpenUI.Lang.Values;
using Xunit;
using Xunit.Abstractions;

namespace OpenUI.Lang.Tests;

public class ConformanceTests
{
    private readonly ITestOutputHelper _output;

    private static string FixturesRoot => ResolveFixturesRoot();

    private static string ResolveFixturesRoot()
    {
        var env = Environment.GetEnvironmentVariable("OPENUI_FIXTURES");
        if (!string.IsNullOrWhiteSpace(env) && Directory.Exists(env))
            return env;

        foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            var current = new DirectoryInfo(start);
            for (var i = 0; i <= 6 && current != null; i++)
            {
                var direct = Path.Combine(current.FullName, "fixtures", "1.0");
                if (File.Exists(Path.Combine(direct, "library.json")))
                    return direct;

                var repoRel = Path.Combine(current.FullName, "tests", "OpenUI.Lang.Tests", "fixtures", "1.0");
                if (File.Exists(Path.Combine(repoRel, "library.json")))
                    return repoRel;

                current = current.Parent;
            }
        }

        throw new DirectoryNotFoundException("Could not locate OpenUI 1.0 conformance fixtures (fixtures/1.0/library.json). Set OPENUI_FIXTURES if running outside the repository.");
    }

    private static LibrarySpec LoadTestLibrary()
    {
        var path = Path.Combine(FixturesRoot, "library.json");
        return LibrarySpec.FromJsonFile(path);
    }

    private static Dictionary<string, Func<IReadOnlyList<OpenUIValue>, OpenUIValue>> TestCustomFunctions => new(StringComparer.Ordinal)
    {
        ["Upper"] = args => new OpenUIString(args.Count > 0 ? args[0].ToDisplayString().ToUpperInvariant() : string.Empty)
    };

    public ConformanceTests(ITestOutputHelper output) => _output = output;

    public static IEnumerable<object[]> AllFixtures()
    {
        var root = FixturesRoot;
        foreach (var areaDir in Directory.GetDirectories(root).OrderBy(d => d, StringComparer.Ordinal))
        {
            var area = Path.GetFileName(areaDir);
            foreach (var caseDir in Directory.GetDirectories(areaDir).OrderBy(d => d, StringComparer.Ordinal))
            {
                var name = Path.GetFileName(caseDir);
                yield return new object[] { area, name, caseDir };
            }
        }
    }

    public static IEnumerable<object[]> InteractionFixtures()
    {
        var root = FixturesRoot;
        foreach (var areaDir in Directory.GetDirectories(root).OrderBy(d => d, StringComparer.Ordinal))
        {
            var area = Path.GetFileName(areaDir);
            foreach (var caseDir in Directory.GetDirectories(areaDir).OrderBy(d => d, StringComparer.Ordinal))
            {
                var name = Path.GetFileName(caseDir);
                if (File.Exists(Path.Combine(caseDir, "interactions.json")))
                {
                    yield return new object[] { area, name, caseDir };
                }
            }
        }
    }

    [Theory]
    [MemberData(nameof(AllFixtures))]
    public void FixturePasses(string area, string name, string caseDir)
    {
        var library = LoadTestLibrary();

        // Validation-only fixture
        var validationPath = Path.Combine(caseDir, "validation.json");
        if (File.Exists(validationPath))
        {
            RunValidationFixture(validationPath);
            return;
        }

        var expectedPath = Path.Combine(caseDir, "expected.json");
        var expectedJson = JsonNode.Parse(File.ReadAllText(expectedPath))!.AsObject();

        var inputPath = Path.Combine(caseDir, "input.oui");
        var chunksPath = Path.Combine(caseDir, "chunks.json");
        var patchPath = Path.Combine(caseDir, "patch.oui");
        var interactionsPath = Path.Combine(caseDir, "interactions.json");

        EvaluationResult evalResult;
        List<string>? mergedNames = null;

        if (File.Exists(chunksPath))
        {
            var chunks = JsonSerializer.Deserialize<string[]>(File.ReadAllText(chunksPath))!;
            var sp = new StreamingParser();
            var evaluator = new Evaluator(library, TestCustomFunctions);
            ParseProgramResult? lastParse = null;
            foreach (var chunk in chunks)
            {
                lastParse = sp.Push(chunk);
                // Must not throw while streaming
                evaluator.Evaluate(lastParse, isStreaming: true);
            }
            var finalStreamParse = sp.EndStream();
            var streamEval = evaluator.Evaluate(finalStreamParse, isStreaming: false);

            // Batch parse of joined chunks must equal streamed result
            var joined = string.Concat(chunks);
            var batchParse = Parser.Parse(joined);
            var batchEval = evaluator.Evaluate(batchParse, isStreaming: false);

            AssertConformanceEqual(expectedJson, streamEval.ToConformanceJson(), $"{area}/{name} (streamed)");
            AssertConformanceEqual(expectedJson, batchEval.ToConformanceJson(), $"{area}/{name} (batch)");
            evalResult = streamEval;
        }
        else if (File.Exists(patchPath))
        {
            var initial = File.ReadAllText(inputPath);
            var patch = File.ReadAllText(patchPath);
            var merged = StatementMerger.MergeStatements(initial, patch);
            var parsed = Parser.Parse(merged);
            mergedNames = parsed.Statements.Select(s => s.Name).ToList();
            var evaluator = new Evaluator(library, TestCustomFunctions);
            evalResult = evaluator.Evaluate(parsed, isStreaming: false);
            AssertConformanceEqual(expectedJson, evalResult.ToConformanceJson(mergedNames), $"{area}/{name}");
        }
        else
        {
            var program = File.ReadAllText(inputPath);
            var parsed = Parser.Parse(program);
            var evaluator = new Evaluator(library, TestCustomFunctions);
            evalResult = evaluator.Evaluate(parsed, isStreaming: false);
            AssertConformanceEqual(expectedJson, evalResult.ToConformanceJson(), $"{area}/{name}");
        }

        // State defaults check if present
        if (expectedJson.TryGetPropertyValue("state", out var expStateNode) && expStateNode is JsonObject expState)
        {
            foreach (var kv in expState)
            {
                var actualVal = evalResult.StateDefaults.TryGetValue(kv.Key, out var sv) ? sv.ToJsonNode() : null;
                Assert.True(JsonDeepEquals(kv.Value, actualVal),
                    $"{area}/{name} state[{kv.Key}]: expected {kv.Value?.ToJsonString()}, got {actualVal?.ToJsonString()}");
            }
        }

        // Roundtrip check
        if (name.Contains("-roundtrip-", StringComparison.Ordinal) && evalResult.Root != null)
        {
            var serialized = Serializer.Serialize(evalResult.Root, library, evalResult.StateDefaults);
            var reParsed = Parser.Parse(serialized);
            var reEval = new Evaluator(library, TestCustomFunctions).Evaluate(reParsed, isStreaming: false);
            Assert.True(JsonDeepEquals(expectedJson["root"], reEval.Root?.ToJsonNode()),
                $"{area}/{name} roundtrip mismatch:\nSerialized:\n{serialized}\nActual:\n{reEval.Root?.ToJsonNode()?.ToJsonString()}");
        }

        // Level-2 interactions are executed in InteractionFixturePasses.
    }

    [Theory]
    [MemberData(nameof(InteractionFixtures))]
    public async Task InteractionFixturePasses(string area, string name, string caseDir)
    {
        var library = LoadTestLibrary();
        var interactionsPath = Path.Combine(caseDir, "interactions.json");
        var inputPath = Path.Combine(caseDir, "input.oui");
        await RunInteractionsFixtureAsync(interactionsPath, File.ReadAllText(inputPath), library, $"{area}/{name}");
    }

    [Fact]
    public void EveryPrefixByteChaos_AllFixturesStreamWithoutCrashing()
    {
        var library = LoadTestLibrary();
        var totalPrefixes = 0;

        foreach (var row in AllFixtures())
        {
            var caseDir = (string)row[2];
            var inputPath = Path.Combine(caseDir, "input.oui");
            var chunksPath = Path.Combine(caseDir, "chunks.json");

            string? text = null;
            if (File.Exists(inputPath))
            {
                text = File.ReadAllText(inputPath);
            }
            else if (File.Exists(chunksPath))
            {
                var chunks = JsonSerializer.Deserialize<string[]>(File.ReadAllText(chunksPath))!;
                text = string.Concat(chunks);
            }

            if (string.IsNullOrEmpty(text))
                continue;

            var sp = new StreamingParser();
            var evaluator = new Evaluator(library, TestCustomFunctions);

            for (var i = 0; i < text.Length; i++)
            {
                var parsed = sp.Push(text.Substring(i, 1));
                evaluator.Evaluate(parsed, isStreaming: true);
                totalPrefixes++;
            }

            var finalParsed = sp.EndStream();
            evaluator.Evaluate(finalParsed, isStreaming: false);
        }

        Assert.True(totalPrefixes > 5000, $"Expected > 5000 character prefixes tested, got {totalPrefixes}");
        _output.WriteLine($"Tested {totalPrefixes} byte-level streaming prefixes with 0 crashes.");
    }

    private static void RunValidationFixture(string path)
    {
        var doc = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        var cases = doc["cases"]!.AsArray();
        foreach (var item in cases)
        {
            var c = item!.AsObject();
            var rulesVal = OpenUIValue.FromJsonElement(JsonSerializer.Deserialize<JsonElement>(c["rules"]!.ToJsonString()));
            var val = OpenUIValue.FromJsonElement(JsonSerializer.Deserialize<JsonElement>(c["value"]?.ToJsonString() ?? "null"));
            var expectedValid = c["valid"]!.GetValue<bool>();
            var err = Validator.Validate(val, rulesVal as OpenUIObject);
            var actualValid = err == null;
            Assert.Equal(expectedValid, actualValid);
        }
    }

    private static async Task RunInteractionsFixtureAsync(string path, string program, LibrarySpec library, string label)
    {
        var doc = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        var interactions = doc["interactions"]!.AsArray();
        var toolResponses = new Dictionary<string, OpenUIValue>(StringComparer.Ordinal);
        var runtime = new OpenUIRuntime(library, TestCustomFunctions)
        {
            ToolProvider = new DictToolProvider(toolResponses)
        };

        // Pre-apply initial tool responses before mounting
        var idx = 0;
        while (idx < interactions.Count && interactions[idx]!.AsObject().ContainsKey("tool"))
        {
            var obj = interactions[idx]!.AsObject();
            var toolName = obj["tool"]!.GetValue<string>();
            var resEl = JsonSerializer.Deserialize<JsonElement>(obj["result"]?.ToJsonString() ?? "null");
            toolResponses[toolName] = OpenUIValue.FromJsonElement(resEl);
            idx++;
        }

        runtime.LoadProgram(program);

        for (; idx < interactions.Count; idx++)
        {
            var obj = interactions[idx]!.AsObject();
            if (obj.TryGetPropertyValue("tool", out var toolNode))
            {
                var toolName = toolNode!.GetValue<string>();
                var resEl = JsonSerializer.Deserialize<JsonElement>(obj["result"]?.ToJsonString() ?? "null");
                toolResponses[toolName] = OpenUIValue.FromJsonElement(resEl);
            }
            else if (obj.TryGetPropertyValue("type", out var typeNode) && typeNode is JsonArray typeArr)
            {
                runtime.SetUserFieldInput(typeArr[0]!.GetValue<string>(), typeArr[1]!.GetValue<string>());
            }
            else if (obj.TryGetPropertyValue("click", out var clickNode))
            {
                await runtime.TriggerButtonAsync(clickNode!.GetValue<string>());
            }
        }

        var expected = doc["expected"]!.AsObject();
        if (expected.TryGetPropertyValue("events", out var expEventsNode) && expEventsNode is JsonArray expEvents)
        {
            Assert.Equal(expEvents.Count, runtime.EmittedEvents.Count);
            for (var i = 0; i < expEvents.Count; i++)
            {
                var expEv = expEvents[i]!.AsObject();
                var actEv = runtime.EmittedEvents[i];
                if (expEv.TryGetPropertyValue("type", out var t))
                    Assert.Equal(t!.GetValue<string>(), actEv.Type);
                if (expEv.TryGetPropertyValue("humanFriendlyMessage", out var m))
                    Assert.Equal(m!.GetValue<string>(), actEv.HumanFriendlyMessage);
                if (expEv.TryGetPropertyValue("formName", out var fn))
                {
                    if (fn == null)
                        Assert.Null(actEv.FormName);
                    else
                        Assert.Equal(fn.GetValue<string>(), actEv.FormName);
                }
                if (expEv.TryGetPropertyValue("params", out var p) && p is JsonObject pObj)
                {
                    Assert.NotNull(actEv.Params);
                    foreach (var kv in pObj)
                    {
                        Assert.True(JsonDeepEquals(kv.Value, actEv.Params![kv.Key]),
                            $"{label} event[{i}].params[{kv.Key}] mismatch");
                    }
                }
                if (expEv.TryGetPropertyValue("formState", out var fs) && fs is JsonObject fsObj)
                {
                    Assert.True(JsonDeepEquals(fsObj, actEv.FormState),
                        $"{label} event[{i}].formState mismatch: expected {fsObj.ToJsonString()}, got {actEv.FormState.ToJsonString()}");
                }
            }
        }

        if (expected.TryGetPropertyValue("state", out var expStateNode) && expStateNode is JsonObject expState)
        {
            foreach (var kv in expState)
            {
                var actual = runtime.StateStore.TryGetValue(kv.Key, out var sv) ? sv.ToJsonNode() : null;
                Assert.True(JsonDeepEquals(kv.Value, actual),
                    $"{label} final state[{kv.Key}]: expected {kv.Value?.ToJsonString()}, got {actual?.ToJsonString()}");
            }
        }
    }

    private static void AssertConformanceEqual(JsonObject expected, JsonObject actual, string label)
    {
        Assert.True(JsonDeepEquals(expected["root"], actual["root"]),
            $"{label} root mismatch:\nExpected: {expected["root"]?.ToJsonString()}\nActual:   {actual["root"]?.ToJsonString()}");

        Assert.Equal(expected["incomplete"]?.GetValue<bool>() ?? false, actual["incomplete"]?.GetValue<bool>() ?? false);

        // unresolved & orphans as sets
        var expUnres = (expected["unresolved"]?.AsArray() ?? new JsonArray()).Select(x => x!.GetValue<string>()).ToHashSet();
        var actUnres = (actual["unresolved"]?.AsArray() ?? new JsonArray()).Select(x => x!.GetValue<string>()).ToHashSet();
        Assert.True(expUnres.SetEquals(actUnres), $"{label} unresolved mismatch: expected [{string.Join(",", expUnres)}], got [{string.Join(",", actUnres)}]");

        var expOrph = (expected["orphans"]?.AsArray() ?? new JsonArray()).Select(x => x!.GetValue<string>()).ToHashSet();
        var actOrph = (actual["orphans"]?.AsArray() ?? new JsonArray()).Select(x => x!.GetValue<string>()).ToHashSet();
        Assert.True(expOrph.SetEquals(actOrph), $"{label} orphans mismatch: expected [{string.Join(",", expOrph)}], got [{string.Join(",", actOrph)}]");

        // errors as multiset
        var expErrs = expected["errors"]?.AsArray() ?? new JsonArray();
        var actErrs = actual["errors"]?.AsArray() ?? new JsonArray();
        Assert.True(expErrs.Count == actErrs.Count,
            $"{label} error count mismatch: expected {expErrs.Count} ({expErrs.ToJsonString()}), got {actErrs.Count} ({actErrs.ToJsonString()})");

        var unmatched = actErrs.Select(e => e!.AsObject()).ToList();
        foreach (var e in expErrs)
        {
            var eo = e!.AsObject();
            var expCode = eo["code"]!.GetValue<string>();
            var expStmt = eo.TryGetPropertyValue("statementId", out var s) && s != null ? s.GetValue<string>() : null;
            var matchIdx = unmatched.FindIndex(a =>
                a["code"]!.GetValue<string>() == expCode &&
                (expStmt == null || (a.TryGetPropertyValue("statementId", out var asNode) && asNode?.GetValue<string>() == expStmt)));
            Assert.True(matchIdx >= 0, $"{label} missing expected error ({expCode}, {expStmt}) in {actErrs.ToJsonString()}");
            unmatched.RemoveAt(matchIdx);
        }

        if (expected.TryGetPropertyValue("statements", out var expStmts) && expStmts is JsonArray expArr)
        {
            Assert.True(JsonDeepEquals(expArr, actual["statements"]),
                $"{label} statements mismatch: expected {expArr.ToJsonString()}, got {actual["statements"]?.ToJsonString()}");
        }
    }

    private static bool JsonDeepEquals(JsonNode? a, JsonNode? b)
    {
        if (a is null && b is null) return true;
        if (a is null || b is null) return false;
        if (a is JsonObject oa && b is JsonObject ob)
        {
            if (oa.Count != ob.Count) return false;
            foreach (var kv in oa)
            {
                if (!ob.TryGetPropertyValue(kv.Key, out var vNode) || !JsonDeepEquals(kv.Value, vNode))
                    return false;
            }
            return true;
        }
        if (a is JsonArray aa && b is JsonArray ab)
        {
            if (aa.Count != ab.Count) return false;
            for (var i = 0; i < aa.Count; i++)
            {
                if (!JsonDeepEquals(aa[i], ab[i])) return false;
            }
            return true;
        }
        if (a is JsonValue va && b is JsonValue vb)
        {
            var ea = JsonSerializer.Deserialize<JsonElement>(va.ToJsonString());
            var eb = JsonSerializer.Deserialize<JsonElement>(vb.ToJsonString());
            if (ea.ValueKind == JsonValueKind.Number && eb.ValueKind == JsonValueKind.Number)
                return Math.Abs(ea.GetDouble() - eb.GetDouble()) < 1e-9;
            return ea.ValueKind == eb.ValueKind && ea.ToString() == eb.ToString();
        }
        return false;
    }

    private sealed class DictToolProvider : IToolProvider
    {
        private readonly Dictionary<string, OpenUIValue> _responses;
        public DictToolProvider(Dictionary<string, OpenUIValue> responses) => _responses = responses;

        public Task<OpenUIValue> InvokeAsync(string toolName, OpenUIValue args, CancellationToken ct = default)
        {
            if (!_responses.TryGetValue(toolName, out var val))
                throw new KeyNotFoundException($"Tool '{toolName}' not found");
            return Task.FromResult(val);
        }
    }
}
