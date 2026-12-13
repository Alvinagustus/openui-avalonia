namespace OpenUI.Lang.Parsing;

public enum StatementKind
{
    Value,
    State,
    Query,
    Mutation
}

public sealed record StatementNode(string Name, StatementKind Kind, ExprNode Value, string RawText);

public abstract record ExprNode;

public sealed record NullLiteralExpr : ExprNode
{
    public static readonly NullLiteralExpr Instance = new();
}
public sealed record BoolLiteralExpr(bool Value) : ExprNode;
public sealed record NumberLiteralExpr(double Value) : ExprNode;
public sealed record StringLiteralExpr(string Value) : ExprNode;
public sealed record ReferenceExpr(string Name) : ExprNode;
public sealed record ArrayExpr(IReadOnlyList<ExprNode> Elements) : ExprNode;
public sealed record ObjectEntry(string Key, ExprNode Value);
public sealed record ObjectExpr(IReadOnlyList<ObjectEntry> Entries) : ExprNode;
public sealed record CallExpr(string Name, bool IsFunction, IReadOnlyList<ExprNode> Arguments) : ExprNode;
public sealed record MemberAccessExpr(ExprNode Target, string Field) : ExprNode;
public sealed record IndexAccessExpr(ExprNode Target, ExprNode Index) : ExprNode;
public sealed record UnaryExpr(string Op, ExprNode Operand) : ExprNode;
public sealed record BinaryExpr(string Op, ExprNode Left, ExprNode Right) : ExprNode;
public sealed record TernaryExpr(ExprNode Condition, ExprNode TrueBranch, ExprNode FalseBranch) : ExprNode;
public sealed record BindingAssignExpr(string StateName, ExprNode Value) : ExprNode;
