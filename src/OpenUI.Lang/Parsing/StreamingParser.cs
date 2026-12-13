using System.Text;
using OpenUI.Lang.Lexing;

namespace OpenUI.Lang.Parsing;

/// <summary>
/// Section 4 Streaming parser.
/// Guarantees that at stream end, the result equals a batch parse of the full text.
/// </summary>
public sealed class StreamingParser
{
    private readonly StringBuilder _buffer = new();
    private string _lastCompletedPrefix = string.Empty;
    private readonly List<StatementNode> _completedStatements = new();
    private bool _streamEnded;

    public bool IsStreaming => !_streamEnded;

    public ParseProgramResult Push(string chunk)
    {
        if (_streamEnded)
        {
            _buffer.Clear();
            _lastCompletedPrefix = string.Empty;
            _completedStatements.Clear();
            _streamEnded = false;
        }

        _buffer.Append(chunk);
        return ParseCurrent(isEndOfStream: false);
    }

    public ParseProgramResult EndStream()
    {
        _streamEnded = true;
        return ParseCurrent(isEndOfStream: true);
    }

    private ParseProgramResult ParseCurrent(bool isEndOfStream)
    {
        var raw = _buffer.ToString();
        if (isEndOfStream)
        {
            return Parser.Parse(raw, closeImplicitly: false);
        }

        var prepared = SourcePreprocessor.Prepare(raw);
        var hadText = !string.IsNullOrWhiteSpace(prepared);

        // Rule 4: Reconciliation if prefix changed (e.g., fence opener arrived)
        if (!prepared.StartsWith(_lastCompletedPrefix, StringComparison.Ordinal))
        {
            _lastCompletedPrefix = string.Empty;
            _completedStatements.Clear();
        }

        var tailText = prepared[_lastCompletedPrefix.Length..];
        var rawStatements = StatementSplitter.Split(tailText, isStreaming: true);

        // All statements except the last (or even the last if a trailing newline & non-provisional)
        // Only treat a statement as completed if it ended before the end of tailText and is not provisional.
        var consumedLen = 0;
        var pendingRaw = string.Empty;

        if (rawStatements.Count > 0)
        {
            for (var i = 0; i < rawStatements.Count; i++)
            {
                var st = rawStatements[i];
                var isAtVeryEnd = st.EndIndex >= tailText.Length && !tailText.EndsWith('\n');
                if (!isAtVeryEnd && !st.IsProvisionalTernary && i < rawStatements.Count - 1)
                {
                    if (Parser.TryParseStatement(st.Text, out var parsed) && parsed != null)
                    {
                        _completedStatements.Add(parsed);
                    }
                    consumedLen = st.EndIndex;
                }
                else if (i == rawStatements.Count - 1 && !st.IsProvisionalTernary && tailText.EndsWith('\n')
                         && !ImplicitCloser.Close(st.Text).WasIncomplete)
                {
                    // Ended with newline and complete, check ternary rule: next line's first non-ws hasn't arrived yet!
                    // Per Section 4 rule 1: wait for next line's first non-whitespace char -> keep in pending!
                    pendingRaw = tailText[consumedLen..];
                    break;
                }
                else
                {
                    pendingRaw = tailText[consumedLen..];
                    break;
                }
            }
        }

        if (consumedLen > 0)
        {
            _lastCompletedPrefix = prepared[..(_lastCompletedPrefix.Length + consumedLen)];
        }

        var resultStatements = new List<StatementNode>(_completedStatements);
        var completedNames = new HashSet<string>(_completedStatements.Select(s => s.Name), StringComparer.Ordinal);
        var incomplete = false;

        if (!string.IsNullOrWhiteSpace(pendingRaw))
        {
            var closed = ImplicitCloser.Close(pendingRaw);
            incomplete = closed.WasIncomplete;
            var pendingSplits = StatementSplitter.Split(closed.Text, isStreaming: false);
            foreach (var ps in pendingSplits)
            {
                if (Parser.TryParseStatement(ps.Text, out var parsed) && parsed != null)
                {
                    // Rule 3: Pending statement that needed implicit closing never overwrites completed
                    if (incomplete && completedNames.Contains(parsed.Name))
                        continue;
                    resultStatements.Add(parsed);
                }
            }
        }

        return new ParseProgramResult
        {
            Statements = resultStatements,
            Incomplete = incomplete,
            HadText = hadText
        };
    }
}
