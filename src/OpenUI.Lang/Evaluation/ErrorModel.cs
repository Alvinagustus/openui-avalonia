using System.Text.Json.Nodes;

namespace OpenUI.Lang.Evaluation;

public sealed record OpenUIError(
    string Source,
    string Code,
    string? StatementId,
    string? Component,
    string? Path,
    string Message,
    string? Hint = null,
    string? Severity = null,
    string? ToolName = null
)
{
    public JsonObject ToJsonObject()
    {
        var obj = new JsonObject
        {
            ["source"] = Source,
            ["code"] = Code
        };
        if (StatementId != null) obj["statementId"] = StatementId;
        if (Component != null) obj["component"] = Component;
        if (Path != null) obj["path"] = Path;
        obj["message"] = Message;
        if (Hint != null) obj["hint"] = Hint;
        if (Severity != null) obj["severity"] = Severity;
        if (ToolName != null) obj["toolName"] = ToolName;
        return obj;
    }

    public JsonObject ToSummaryJsonObject()
    {
        var obj = new JsonObject { ["code"] = Code };
        if (StatementId != null) obj["statementId"] = StatementId;
        return obj;
    }
}
