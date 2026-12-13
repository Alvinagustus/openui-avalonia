using OpenUI.Lang.Lexing;

namespace OpenUI.Lang.Parsing;

public sealed class ParseProgramResult
{
    public required List<StatementNode> Statements { get; init; }
    public bool Incomplete { get; init; }
    public bool HadText { get; init; }
}

public static class Parser
{
    public static ParseProgramResult Parse(string rawInput, bool closeImplicitly = false)
    {
        var prepared = SourcePreprocessor.Prepare(rawInput);
        var hadText = !string.IsNullOrWhiteSpace(prepared);
        var incomplete = false;

        if (closeImplicitly && hadText)
        {
            var closed = ImplicitCloser.Close(prepared);
            prepared = closed.Text;
            incomplete = closed.WasIncomplete;
        }
        else if (hadText)
        {
            // Check if raw prepared has unclosed strings/brackets for metadata
            incomplete = ImplicitCloser.Close(prepared).WasIncomplete;
            if (incomplete)
            {
                prepared = ImplicitCloser.Close(prepared).Text;
            }
        }

        var rawStatements = StatementSplitter.Split(prepared, isStreaming: false);
        var statements = new List<StatementNode>();

        foreach (var raw in rawStatements)
        {
            if (TryParseStatement(raw.Text, out var stmt) && stmt != null)
            {
                statements.Add(stmt);
            }
        }

        return new ParseProgramResult
        {
            Statements = statements,
            Incomplete = incomplete,
            HadText = hadText
        };
    }

    public static bool TryParseStatement(string rawStatement, out StatementNode? statement)
    {
        statement = null;
        var tokens = Lexer.Tokenize(rawStatement);
        var cursor = new TokenCursor(tokens);
        cursor.SkipNewlines();

        if (cursor.IsAtEnd) return false;

        var first = cursor.Peek();
        if (first.Kind is not (TokenKind.Identifier or TokenKind.ComponentName or TokenKind.StateName))
            return false;

        if (cursor.Peek(1).Kind != TokenKind.Assign)
            return false;

        var name = first.Text;
        cursor.Advance(); // name
        cursor.Advance(); // =
        cursor.SkipNewlines();

        if (cursor.IsAtEnd) return false;

        var expr = ParseExpression(cursor);
        if (expr == null) return false;

        var kind = ClassifyStatement(name, expr);
        statement = new StatementNode(name, kind, expr, rawStatement);
        return true;
    }

    private static StatementKind ClassifyStatement(string name, ExprNode expr)
    {
        if (expr is CallExpr call && !call.IsFunction)
        {
            if (call.Name == "Query") return StatementKind.Query;
            if (call.Name == "Mutation") return StatementKind.Mutation;
        }
        if (name.StartsWith('$')) return StatementKind.State;
        return StatementKind.Value;
    }

    private static ExprNode? ParseExpression(TokenCursor c) => ParseAssignmentOrTernary(c);

    private static ExprNode? ParseAssignmentOrTernary(TokenCursor c)
    {
        // Section 1.5: Inside an expression, $name = expression parses as a binding assignment
        if (c.Peek().Kind == TokenKind.StateName && c.Peek(1).Kind == TokenKind.Assign)
        {
            var stateName = c.Advance().Text;
            c.Advance(); // =
            c.SkipNewlines();
            var val = ParseExpression(c);
            return val == null ? null : new BindingAssignExpr(stateName, val);
        }
        return ParseTernary(c);
    }

    private static ExprNode? ParseTernary(TokenCursor c)
    {
        var cond = ParseOr(c);
        if (cond == null) return null;

        c.SkipNewlines();
        if (c.Match(TokenKind.Question))
        {
            c.SkipNewlines();
            var tBranch = ParseTernary(c);
            if (tBranch == null) return null;
            c.SkipNewlines();
            if (!c.Match(TokenKind.Colon)) return null;
            c.SkipNewlines();
            var fBranch = ParseTernary(c);
            if (fBranch == null) return null;
            return new TernaryExpr(cond, tBranch, fBranch);
        }
        return cond;
    }

    private static ExprNode? ParseOr(TokenCursor c)
    {
        var left = ParseAnd(c);
        if (left == null) return null;
        while (c.Peek().Kind == TokenKind.Or)
        {
            var op = c.Advance().Text;
            c.SkipNewlines();
            var right = ParseAnd(c);
            if (right == null) return null;
            left = new BinaryExpr(op, left, right);
        }
        return left;
    }

    private static ExprNode? ParseAnd(TokenCursor c)
    {
        var left = ParseEquality(c);
        if (left == null) return null;
        while (c.Peek().Kind == TokenKind.And)
        {
            var op = c.Advance().Text;
            c.SkipNewlines();
            var right = ParseEquality(c);
            if (right == null) return null;
            left = new BinaryExpr(op, left, right);
        }
        return left;
    }

    private static ExprNode? ParseEquality(TokenCursor c)
    {
        var left = ParseComparison(c);
        if (left == null) return null;
        while (c.Peek().Kind is TokenKind.Eq or TokenKind.Neq)
        {
            var op = c.Advance().Text;
            c.SkipNewlines();
            var right = ParseComparison(c);
            if (right == null) return null;
            left = new BinaryExpr(op, left, right);
        }
        return left;
    }

    private static ExprNode? ParseComparison(TokenCursor c)
    {
        var left = ParseAdditive(c);
        if (left == null) return null;
        while (c.Peek().Kind is TokenKind.Gt or TokenKind.Lt or TokenKind.Gte or TokenKind.Lte)
        {
            var op = c.Advance().Text;
            c.SkipNewlines();
            var right = ParseAdditive(c);
            if (right == null) return null;
            left = new BinaryExpr(op, left, right);
        }
        return left;
    }

    private static ExprNode? ParseAdditive(TokenCursor c)
    {
        var left = ParseMultiplicative(c);
        if (left == null) return null;
        while (c.Peek().Kind is TokenKind.Plus or TokenKind.Minus)
        {
            var op = c.Advance().Text;
            c.SkipNewlines();
            var right = ParseMultiplicative(c);
            if (right == null) return null;
            left = new BinaryExpr(op, left, right);
        }
        return left;
    }

    private static ExprNode? ParseMultiplicative(TokenCursor c)
    {
        var left = ParseUnary(c);
        if (left == null) return null;
        while (c.Peek().Kind is TokenKind.Star or TokenKind.Slash or TokenKind.Percent)
        {
            var op = c.Advance().Text;
            c.SkipNewlines();
            var right = ParseUnary(c);
            if (right == null) return null;
            left = new BinaryExpr(op, left, right);
        }
        return left;
    }

    private static ExprNode? ParseUnary(TokenCursor c)
    {
        if (c.Peek().Kind is TokenKind.Bang or TokenKind.Minus)
        {
            var op = c.Advance().Text;
            var operand = ParseUnary(c);
            return operand == null ? null : new UnaryExpr(op, operand);
        }
        return ParsePostfix(c);
    }

    private static ExprNode? ParsePostfix(TokenCursor c)
    {
        var expr = ParsePrimary(c);
        if (expr == null) return null;

        while (true)
        {
            if (c.Peek().Kind == TokenKind.Dot)
            {
                c.Advance();
                var fieldTok = c.Peek();
                if (fieldTok.Kind is TokenKind.Eof or TokenKind.Newline) break;
                c.Advance();
                var fieldName = TokenAsKey(fieldTok);
                expr = new MemberAccessExpr(expr, fieldName);
            }
            else if (c.Peek().Kind == TokenKind.LBracket)
            {
                c.Advance();
                c.SkipNewlines();
                var idxExpr = ParseExpression(c);
                if (idxExpr == null) return null;
                c.SkipNewlines();
                c.Match(TokenKind.RBracket);
                expr = new IndexAccessExpr(expr, idxExpr);
            }
            else
            {
                break;
            }
        }
        return expr;
    }

    private static ExprNode? ParsePrimary(TokenCursor c)
    {
        c.SkipNewlines();
        var tok = c.Peek();
        switch (tok.Kind)
        {
            case TokenKind.KeywordNull:
                c.Advance();
                return NullLiteralExpr.Instance;
            case TokenKind.KeywordTrue:
                c.Advance();
                return new BoolLiteralExpr(true);
            case TokenKind.KeywordFalse:
                c.Advance();
                return new BoolLiteralExpr(false);
            case TokenKind.Number:
                c.Advance();
                return new NumberLiteralExpr(tok.NumberValue);
            case TokenKind.InvalidNumber:
                c.Advance();
                return new NumberLiteralExpr(0);
            case TokenKind.String:
                c.Advance();
                return new StringLiteralExpr(tok.StringValue);
            case TokenKind.LParen:
                c.Advance();
                c.SkipNewlines();
                var inner = ParseExpression(c);
                c.SkipNewlines();
                c.Match(TokenKind.RParen);
                return inner;
            case TokenKind.LBracket:
                return ParseArray(c);
            case TokenKind.LBrace:
                return ParseObject(c);
            case TokenKind.FunctionName:
                {
                    var fn = c.Advance().Text[1..]; // drop '@'
                    if (c.Peek().Kind == TokenKind.LParen)
                    {
                        var args = ParseArgumentList(c);
                        return new CallExpr(fn, IsFunction: true, args);
                    }
                    return new ReferenceExpr("@" + fn);
                }
            case TokenKind.ComponentName:
                {
                    var name = c.Advance().Text;
                    if (c.Peek().Kind == TokenKind.LParen)
                    {
                        var args = ParseArgumentList(c);
                        return new CallExpr(name, IsFunction: false, args);
                    }
                    return new ReferenceExpr(name);
                }
            case TokenKind.Identifier:
            case TokenKind.StateName:
                c.Advance();
                return new ReferenceExpr(tok.Text);
            default:
                return null;
        }
    }

    private static List<ExprNode> ParseArgumentList(TokenCursor c)
    {
        var args = new List<ExprNode>();
        c.Match(TokenKind.LParen);
        while (true)
        {
            c.SkipNewlines();
            if (c.Peek().Kind is TokenKind.RParen or TokenKind.Eof) break;
            var arg = ParseExpression(c);
            if (arg == null)
            {
                // Skip stuck token to avoid infinite loop
                if (c.Peek().Kind is not (TokenKind.RParen or TokenKind.Eof)) c.Advance();
                else break;
                continue;
            }
            args.Add(arg);
            c.SkipNewlines();
            c.Match(TokenKind.Comma);
        }
        c.Match(TokenKind.RParen);
        return args;
    }

    private static ExprNode ParseArray(TokenCursor c)
    {
        c.Match(TokenKind.LBracket);
        var items = new List<ExprNode>();
        while (true)
        {
            c.SkipNewlines();
            if (c.Peek().Kind is TokenKind.RBracket or TokenKind.Eof) break;
            var item = ParseExpression(c);
            if (item == null)
            {
                if (c.Peek().Kind is not (TokenKind.RBracket or TokenKind.Eof)) c.Advance();
                else break;
                continue;
            }
            items.Add(item);
            c.SkipNewlines();
            c.Match(TokenKind.Comma);
        }
        c.Match(TokenKind.RBracket);
        return new ArrayExpr(items);
    }

    private static ExprNode ParseObject(TokenCursor c)
    {
        c.Match(TokenKind.LBrace);
        var entries = new List<ObjectEntry>();
        while (true)
        {
            c.SkipNewlines();
            if (c.Peek().Kind is TokenKind.RBrace or TokenKind.Eof) break;
            var keyTok = c.Advance();
            var key = TokenAsKey(keyTok);
            c.SkipNewlines();
            if (!c.Match(TokenKind.Colon))
            {
                // Malformed entry, skip until comma or rbrace
                while (c.Peek().Kind is not (TokenKind.Comma or TokenKind.RBrace or TokenKind.Eof))
                    c.Advance();
                c.Match(TokenKind.Comma);
                continue;
            }
            c.SkipNewlines();
            var val = ParseExpression(c) ?? NullLiteralExpr.Instance;
            entries.Add(new ObjectEntry(key, val));
            c.SkipNewlines();
            c.Match(TokenKind.Comma);
        }
        c.Match(TokenKind.RBrace);
        return new ObjectExpr(entries);
    }

    private static string TokenAsKey(Token t) => t.Kind switch
    {
        TokenKind.String => t.StringValue,
        TokenKind.StateName => t.Text.Length > 1 ? t.Text[1..] : "?",
        TokenKind.Identifier or TokenKind.ComponentName or TokenKind.Number
            or TokenKind.KeywordTrue or TokenKind.KeywordFalse or TokenKind.KeywordNull => t.Text,
        _ => "?"
    };

    private sealed class TokenCursor
    {
        private readonly List<Token> _tokens;
        private int _pos;

        public TokenCursor(List<Token> tokens) => _tokens = tokens;

        public bool IsAtEnd => _pos >= _tokens.Count || _tokens[_pos].Kind == TokenKind.Eof;

        public Token Peek(int offset = 0)
        {
            var idx = _pos + offset;
            return idx >= 0 && idx < _tokens.Count ? _tokens[idx] : _tokens[^1];
        }

        public Token Advance()
        {
            var t = Peek();
            if (!IsAtEnd) _pos++;
            return t;
        }

        public bool Match(TokenKind kind)
        {
            if (Peek().Kind != kind) return false;
            Advance();
            return true;
        }

        public void SkipNewlines()
        {
            while (Peek().Kind == TokenKind.Newline) Advance();
        }
    }
}
