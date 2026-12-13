using OpenUI.Lang.Lexing;

namespace OpenUI.Lang.Parsing;

/// <summary>
/// Section 1.4 Statement boundaries.
/// Shared byte-for-byte by batch parser, streaming parser, and edit merge.
/// </summary>
public static class StatementSplitter
{
    public readonly record struct RawStatement(string Text, int EndIndex, bool IsProvisionalTernary);

    public static List<RawStatement> Split(string preparedText, bool isStreaming = false)
    {
        var results = new List<RawStatement>();
        if (string.IsNullOrEmpty(preparedText))
            return results;

        var start = 0;
        var len = preparedText.Length;
        var depth = 0;
        char? openQuote = null;

        // Track ternary state at bracket depth 0:
        // We count open '?' that haven't yet seen a complete operand after ':'.
        var openTernaries = 0;
        var awaitingColon = false;
        var awaitingFalseOperand = false;

        bool IsStatementContinuation(int newlineIndex)
        {
            if (depth > 0 || openQuote.HasValue) return true;
            if (openTernaries > 0) return true;

            // Look ahead at next line's first non-whitespace char
            var j = newlineIndex + 1;
            while (j < len && (preparedText[j] == ' ' || preparedText[j] == '\t')) j++;
            if (j < len && preparedText[j] == '?') return true;

            return false;
        }

        for (var i = 0; i < len; i++)
        {
            var c = preparedText[i];

            if (openQuote.HasValue)
            {
                if (c == '\\' && i + 1 < len)
                {
                    i++;
                }
                else if (c == openQuote.Value)
                {
                    openQuote = null;
                    if (depth == 0 && awaitingFalseOperand)
                    {
                        openTernaries = Math.Max(0, openTernaries - 1);
                        awaitingFalseOperand = openTernaries > 0;
                    }
                }
                continue;
            }

            switch (c)
            {
                case '"':
                case '\'':
                    openQuote = c;
                    break;
                case '(':
                case '[':
                case '{':
                    depth++;
                    break;
                case ')':
                case ']':
                case '}':
                    if (depth > 0)
                    {
                        depth--;
                        if (depth == 0 && awaitingFalseOperand)
                        {
                            openTernaries = Math.Max(0, openTernaries - 1);
                            awaitingFalseOperand = openTernaries > 0;
                        }
                    }
                    break;
                case '?':
                    if (depth == 0)
                    {
                        openTernaries++;
                        awaitingColon = true;
                        awaitingFalseOperand = false;
                    }
                    break;
                case ':':
                    if (depth == 0 && awaitingColon)
                    {
                        awaitingColon = false;
                        awaitingFalseOperand = true;
                    }
                    break;
                case '\n':
                    if (!IsStatementContinuation(i))
                    {
                        // Check if streaming and next line has no non-whitespace yet -> provisional!
                        var provisional = false;
                        if (isStreaming)
                        {
                            var j = i + 1;
                            while (j < len && (preparedText[j] == ' ' || preparedText[j] == '\t')) j++;
                            if (j >= len) provisional = true;
                        }

                        var slice = preparedText[start..i].Trim();
                        if (slice.Length > 0)
                        {
                            results.Add(new RawStatement(slice, i + 1, provisional));
                        }
                        start = i + 1;
                        openTernaries = 0;
                        awaitingColon = false;
                        awaitingFalseOperand = false;
                    }
                    break;
                default:
                    if (depth == 0 && awaitingFalseOperand && !char.IsWhiteSpace(c))
                    {
                        // Complete operand after ':' started; if it's an identifier/number/etc.,
                        // wait for any postfix/operator? Actually Section 1.4: "until the first complete operand after its matching ':'"
                        // If it's an identifier or number, let's consume the token; if it's '(' '[' '{' '"' '\'' it's handled above.
                        if (char.IsLetterOrDigit(c) || c == '_' || c == '$' || c == '@')
                        {
                            while (i + 1 < len && (char.IsLetterOrDigit(preparedText[i + 1]) || preparedText[i + 1] == '_' || preparedText[i + 1] == '.'))
                                i++;
                            // Only close if not followed by '(' (a call's '(' will open depth > 0)
                            var k = i + 1;
                            while (k < len && (preparedText[k] == ' ' || preparedText[k] == '\t')) k++;
                            if (k >= len || preparedText[k] != '(')
                            {
                                openTernaries = Math.Max(0, openTernaries - 1);
                                awaitingFalseOperand = openTernaries > 0;
                            }
                        }
                    }
                    break;
            }
        }

        if (start < len)
        {
            var tail = preparedText[start..].Trim();
            if (tail.Length > 0)
            {
                results.Add(new RawStatement(tail, len, false));
            }
        }

        return results;
    }
}
