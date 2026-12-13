using OpenUI.Lang.Lexing;

namespace OpenUI.Lang.Parsing;

/// <summary>
/// Section 7 Incremental editing: MergeStatements(currentProgram, patchText).
/// </summary>
public static class StatementMerger
{
    public static string MergeStatements(string currentProgram, string patchText)
    {
        var currentPrepared = SourcePreprocessor.Prepare(currentProgram);
        var patchPrepared = SourcePreprocessor.Prepare(patchText);

        var currentSplits = StatementSplitter.Split(currentPrepared, isStreaming: false);
        var patchSplits = StatementSplitter.Split(patchPrepared, isStreaming: false);

        var orderedNames = new List<string>();
        var map = new Dictionary<string, (StatementNode Node, string Raw)>(StringComparer.Ordinal);

        void Apply(StatementSplitter.RawStatement raw, bool isPatch)
        {
            if (!Parser.TryParseStatement(raw.Text, out var stmt) || stmt == null)
                return;

            // Section 7: Top-level `name = null` in a patch deletes the statement
            if (isPatch && stmt.Value is NullLiteralExpr)
            {
                map.Remove(stmt.Name);
                orderedNames.RemoveAll(n => n == stmt.Name);
                return;
            }

            if (map.ContainsKey(stmt.Name))
            {
                map[stmt.Name] = (stmt, raw.Text);
            }
            else
            {
                orderedNames.Add(stmt.Name);
                map[stmt.Name] = (stmt, raw.Text);
            }
        }

        foreach (var s in currentSplits) Apply(s, isPatch: false);
        foreach (var s in patchSplits) Apply(s, isPatch: true);

        // Section 7: After merging, statements `root` cannot reach are removed, unless there is no `root` statement.
        // State declarations are always kept. Statements referenced from Query/Mutation args are reachable.
        if (map.ContainsKey("root"))
        {
            var reachable = new HashSet<string>(StringComparer.Ordinal);
            var queue = new Queue<string>();
            queue.Enqueue("root");
            reachable.Add("root");

            while (queue.Count > 0)
            {
                var curr = queue.Dequeue();
                if (!map.TryGetValue(curr, out var entry)) continue;
                foreach (var refName in CollectReferences(entry.Node.Value))
                {
                    if (map.ContainsKey(refName) && reachable.Add(refName))
                    {
                        queue.Enqueue(refName);
                    }
                }
            }

            // Queries and Mutations are never orphans and their args keep referenced statements alive
            foreach (var kv in map)
            {
                if (kv.Value.Node.Kind is StatementKind.Query or StatementKind.Mutation or StatementKind.State)
                {
                    if (reachable.Add(kv.Key)) queue.Enqueue(kv.Key);
                }
            }
            while (queue.Count > 0)
            {
                var curr = queue.Dequeue();
                if (!map.TryGetValue(curr, out var entry)) continue;
                foreach (var refName in CollectReferences(entry.Node.Value))
                {
                    if (map.ContainsKey(refName) && reachable.Add(refName))
                    {
                        queue.Enqueue(refName);
                    }
                }
            }

            orderedNames.RemoveAll(n => !reachable.Contains(n));
        }

        return string.Join("\n", orderedNames.Select(n => map[n].Raw));
    }

    public static IEnumerable<string> CollectReferences(ExprNode expr)
    {
        switch (expr)
        {
            case ReferenceExpr r:
                if (!r.Name.StartsWith('$') && !r.Name.StartsWith('@'))
                    yield return r.Name;
                break;
            case ArrayExpr a:
                foreach (var el in a.Elements)
                    foreach (var r in CollectReferences(el)) yield return r;
                break;
            case ObjectExpr o:
                foreach (var e in o.Entries)
                    foreach (var r in CollectReferences(e.Value)) yield return r;
                break;
            case CallExpr c:
                foreach (var arg in c.Arguments)
                    foreach (var r in CollectReferences(arg)) yield return r;
                break;
            case MemberAccessExpr m:
                foreach (var r in CollectReferences(m.Target)) yield return r;
                break;
            case IndexAccessExpr idx:
                foreach (var r in CollectReferences(idx.Target)) yield return r;
                foreach (var r in CollectReferences(idx.Index)) yield return r;
                break;
            case UnaryExpr u:
                foreach (var r in CollectReferences(u.Operand)) yield return r;
                break;
            case BinaryExpr b:
                foreach (var r in CollectReferences(b.Left)) yield return r;
                foreach (var r in CollectReferences(b.Right)) yield return r;
                break;
            case TernaryExpr t:
                foreach (var r in CollectReferences(t.Condition)) yield return r;
                foreach (var r in CollectReferences(t.TrueBranch)) yield return r;
                foreach (var r in CollectReferences(t.FalseBranch)) yield return r;
                break;
            case BindingAssignExpr ba:
                foreach (var r in CollectReferences(ba.Value)) yield return r;
                break;
        }
    }
}
