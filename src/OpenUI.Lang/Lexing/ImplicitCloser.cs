using System.Text;

namespace OpenUI.Lang.Lexing;

public static class ImplicitCloser
{
    public readonly record struct CloseResult(string Text, bool WasIncomplete);

    /// <summary>
    /// Section 4 Rule 2:
    /// Closes unterminated strings (adding '\' first if ending mid-escape) and unclosed brackets in reverse order.
    /// Skips mismatched closing brackets without modifying the stack.
    /// </summary>
    public static CloseResult Close(string text)
    {
        if (string.IsNullOrEmpty(text))
            return new CloseResult(string.Empty, false);

        var stack = new Stack<char>();
        char? openQuote = null;
        var trailingEscape = false;

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (openQuote.HasValue)
            {
                if (c == '\\')
                {
                    if (i + 1 < text.Length)
                    {
                        i++;
                    }
                    else
                    {
                        trailingEscape = true;
                    }
                }
                else if (c == openQuote.Value)
                {
                    openQuote = null;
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
                    stack.Push(')');
                    break;
                case '[':
                    stack.Push(']');
                    break;
                case '{':
                    stack.Push('}');
                    break;
                case ')':
                case ']':
                case '}':
                    if (stack.Count > 0 && stack.Peek() == c)
                        stack.Pop();
                    break;
            }
        }

        var incomplete = openQuote.HasValue || stack.Count > 0;
        if (!incomplete)
            return new CloseResult(text, false);

        var sb = new StringBuilder(text.Length + stack.Count + 2);
        sb.Append(text);
        if (openQuote.HasValue)
        {
            if (trailingEscape) sb.Append('\\');
            sb.Append(openQuote.Value);
        }
        while (stack.Count > 0)
        {
            sb.Append(stack.Pop());
        }

        return new CloseResult(sb.ToString(), true);
    }
}
