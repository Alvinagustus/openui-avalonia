using System.Globalization;
using System.Text;

namespace OpenUI.Lang.Lexing;

public enum TokenKind
{
    Identifier,
    ComponentName,
    StateName,
    FunctionName,
    KeywordTrue,
    KeywordFalse,
    KeywordNull,
    Number,
    InvalidNumber,
    String,
    Assign,       // =
    Eq,           // ==
    Neq,          // !=
    Gt,           // >
    Lt,           // <
    Gte,          // >=
    Lte,          // <=
    Plus,         // +
    Minus,        // -
    Star,         // *
    Slash,        // /
    Percent,      // %
    And,          // &&
    Or,           // ||
    Bang,         // !
    Question,     // ?
    Colon,        // :
    Dot,          // .
    Comma,        // ,
    LParen,       // (
    RParen,       // )
    LBracket,     // [
    RBracket,     // ]
    LBrace,       // {
    RBrace,       // }
    Newline,
    Eof
}

public sealed record Token(TokenKind Kind, string Text, double NumberValue = 0, string StringValue = "");

public static class Lexer
{
    public static List<Token> Tokenize(string input)
    {
        var tokens = new List<Token>();
        var i = 0;
        var len = input.Length;
        TokenKind? prevKind = null;

        bool PrevIsValue() => prevKind is TokenKind.Number or TokenKind.String
            or TokenKind.KeywordTrue or TokenKind.KeywordFalse or TokenKind.KeywordNull
            or TokenKind.Identifier or TokenKind.ComponentName or TokenKind.StateName
            or TokenKind.RParen or TokenKind.RBracket;

        void Add(Token t)
        {
            tokens.Add(t);
            if (t.Kind != TokenKind.Newline)
                prevKind = t.Kind;
        }

        while (i < len)
        {
            var c = input[i];

            if (c == ' ' || c == '\t')
            {
                i++;
                continue;
            }
            if (c == '\r')
            {
                i++;
                if (i < len && input[i] == '\n') i++;
                Add(new Token(TokenKind.Newline, "\n"));
                prevKind = TokenKind.Newline;
                continue;
            }
            if (c == '\n')
            {
                i++;
                Add(new Token(TokenKind.Newline, "\n"));
                prevKind = TokenKind.Newline;
                continue;
            }

            // Strings
            if (c == '"' || c == '\'')
            {
                var quote = c;
                i++;
                var sb = new StringBuilder();
                while (i < len)
                {
                    var sc = input[i];
                    if (sc == quote)
                    {
                        i++;
                        break;
                    }
                    if (sc == '\\' && i + 1 < len)
                    {
                        i++;
                        var esc = input[i++];
                        if (quote == '"')
                        {
                            switch (esc)
                            {
                                case 'n': sb.Append('\n'); break;
                                case 't': sb.Append('\t'); break;
                                case 'r': sb.Append('\r'); break;
                                case '"': sb.Append('"'); break;
                                case '\\': sb.Append('\\'); break;
                                case '/': sb.Append('/'); break;
                                case 'b': sb.Append('\b'); break;
                                case 'f': sb.Append('\f'); break;
                                case 'u':
                                    if (i + 4 <= len && int.TryParse(input.AsSpan(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
                                    {
                                        sb.Append((char)code);
                                        i += 4;
                                    }
                                    else
                                    {
                                        sb.Append("\\u");
                                    }
                                    break;
                                default:
                                    sb.Append(esc);
                                    break;
                            }
                        }
                        else
                        {
                            // Single-quoted strings support only \', \\, \n, \t. Any other escaped char is kept as is (backslash + char).
                            switch (esc)
                            {
                                case '\'': sb.Append('\''); break;
                                case '\\': sb.Append('\\'); break;
                                case 'n': sb.Append('\n'); break;
                                case 't': sb.Append('\t'); break;
                                default:
                                    sb.Append('\\');
                                    sb.Append(esc);
                                    break;
                            }
                        }
                    }
                    else
                    {
                        sb.Append(sc);
                        i++;
                    }
                }
                Add(new Token(TokenKind.String, sb.ToString(), StringValue: sb.ToString()));
                continue;
            }

            // Numbers (Section 1.3)
            var isNegNum = c == '-' && i + 1 < len && char.IsAsciiDigit(input[i + 1]) && !PrevIsValue();
            if (char.IsAsciiDigit(c) || isNegNum)
            {
                var start = i;
                if (c == '-') i++;
                while (i < len && char.IsAsciiDigit(input[i])) i++;
                if (i < len && input[i] == '.' && i + 1 < len && char.IsAsciiDigit(input[i + 1]))
                {
                    i++;
                    while (i < len && char.IsAsciiDigit(input[i])) i++;
                }
                var danglingExp = false;
                if (i < len && (input[i] == 'e' || input[i] == 'E'))
                {
                    i++;
                    if (i < len && (input[i] == '+' || input[i] == '-')) i++;
                    if (i < len && char.IsAsciiDigit(input[i]))
                    {
                        while (i < len && char.IsAsciiDigit(input[i])) i++;
                    }
                    else
                    {
                        danglingExp = true;
                    }
                }
                var rawNum = input[start..i];
                if (danglingExp || !double.TryParse(rawNum, NumberStyles.Float, CultureInfo.InvariantCulture, out var numVal))
                {
                    Add(new Token(TokenKind.InvalidNumber, rawNum));
                }
                else
                {
                    Add(new Token(TokenKind.Number, rawNum, NumberValue: numVal == 0 ? 0 : numVal));
                }
                continue;
            }

            // $state_name
            if (c == '$' && i + 1 < len && IsIdentStart(input[i + 1]))
            {
                var start = i;
                i += 2;
                while (i < len && IsIdentPart(input[i])) i++;
                Add(new Token(TokenKind.StateName, input[start..i]));
                continue;
            }

            // @function_name
            if (c == '@' && i + 1 < len && IsIdentStart(input[i + 1]))
            {
                var start = i;
                i += 2;
                while (i < len && IsIdentPart(input[i])) i++;
                Add(new Token(TokenKind.FunctionName, input[start..i]));
                continue;
            }

            // Identifiers & Keywords
            if (IsIdentStart(c))
            {
                var start = i;
                i++;
                while (i < len && IsIdentPart(input[i])) i++;
                var word = input[start..i];
                switch (word)
                {
                    case "true": Add(new Token(TokenKind.KeywordTrue, word)); break;
                    case "false": Add(new Token(TokenKind.KeywordFalse, word)); break;
                    case "null": Add(new Token(TokenKind.KeywordNull, word)); break;
                    default:
                        var kind = char.IsUpper(word[0]) ? TokenKind.ComponentName : TokenKind.Identifier;
                        Add(new Token(kind, word));
                        break;
                }
                continue;
            }

            // Two-char operators
            if (i + 1 < len)
            {
                var two = input.AsSpan(i, 2);
                if (two is "==") { i += 2; Add(new Token(TokenKind.Eq, "==")); continue; }
                if (two is "!=") { i += 2; Add(new Token(TokenKind.Neq, "!=")); continue; }
                if (two is ">=") { i += 2; Add(new Token(TokenKind.Gte, ">=")); continue; }
                if (two is "<=") { i += 2; Add(new Token(TokenKind.Lte, "<=")); continue; }
                if (two is "&&") { i += 2; Add(new Token(TokenKind.And, "&&")); continue; }
                if (two is "||") { i += 2; Add(new Token(TokenKind.Or, "||")); continue; }
            }

            // Single-char operators & punctuation
            i++;
            switch (c)
            {
                case '=': Add(new Token(TokenKind.Assign, "=")); break;
                case '>': Add(new Token(TokenKind.Gt, ">")); break;
                case '<': Add(new Token(TokenKind.Lt, "<")); break;
                case '+': Add(new Token(TokenKind.Plus, "+")); break;
                case '-': Add(new Token(TokenKind.Minus, "-")); break;
                case '*': Add(new Token(TokenKind.Star, "*")); break;
                case '/': Add(new Token(TokenKind.Slash, "/")); break;
                case '%': Add(new Token(TokenKind.Percent, "%")); break;
                case '&': Add(new Token(TokenKind.And, "&&")); break;
                case '|': Add(new Token(TokenKind.Or, "||")); break;
                case '!': Add(new Token(TokenKind.Bang, "!")); break;
                case '?': Add(new Token(TokenKind.Question, "?")); break;
                case ':': Add(new Token(TokenKind.Colon, ":")); break;
                case '.': Add(new Token(TokenKind.Dot, ".")); break;
                case ',': Add(new Token(TokenKind.Comma, ",")); break;
                case '(': Add(new Token(TokenKind.LParen, "(")); break;
                case ')': Add(new Token(TokenKind.RParen, ")")); break;
                case '[': Add(new Token(TokenKind.LBracket, "[")); break;
                case ']': Add(new Token(TokenKind.RBracket, "]")); break;
                case '{': Add(new Token(TokenKind.LBrace, "{")); break;
                case '}': Add(new Token(TokenKind.RBrace, "}")); break;
                default:
                    // Section 1.3: A character that matches no rule is skipped. Lexing never fails.
                    break;
            }
        }

        tokens.Add(new Token(TokenKind.Eof, string.Empty));
        return tokens;
    }

    private static bool IsIdentStart(char c) => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || c == '_';
    private static bool IsIdentPart(char c) => IsIdentStart(c) || (c >= '0' && c <= '9');
}
