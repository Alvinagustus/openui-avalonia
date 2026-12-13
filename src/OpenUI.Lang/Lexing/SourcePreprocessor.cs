using System.Text;
using System.Text.RegularExpressions;

namespace OpenUI.Lang.Lexing;

/// <summary>
/// Section 1.2 Source text preparation:
/// 1. Strip ]]>openui: marker lines (extracting content only)
/// 2. Fence extraction
/// 3. Comment stripping (// and # outside strings)
/// 4. Trimming
/// </summary>
public static class SourcePreprocessor
{
    private static readonly Regex StatementLineStart = new(@"^\s*(\$?[a-zA-Z_][a-zA-Z0-9_]*)\s*=", RegexOptions.Compiled);

    public static string Prepare(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return string.Empty;
        var normalized = raw.Replace("\r\n", "\n").Replace("\r", "\n");

        // Handle stored message markers ]]>openui:...
        normalized = ExtractOpenUIContentFromMarkers(normalized);

        // Step 1: Fence extraction
        var extracted = ExtractFences(normalized);

        // Step 2: Comment stripping
        var stripped = StripComments(extracted);

        // Step 3: Trimming
        return stripped.Trim();
    }

    private static string ExtractOpenUIContentFromMarkers(string text)
    {
        if (!text.Contains("]]>openui:", StringComparison.Ordinal))
            return text;

        var lines = text.Split('\n');
        var sb = new StringBuilder();
        var inContent = false;
        var sawContentMarker = false;

        foreach (var line in lines)
        {
            if (line.StartsWith("]]>openui:content", StringComparison.Ordinal))
            {
                sawContentMarker = true;
                inContent = true;
                continue;
            }
            if (line.StartsWith("]]>openui:", StringComparison.Ordinal))
            {
                inContent = false;
                continue;
            }
            if (inContent)
            {
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(line);
            }
        }

        return sawContentMarker ? sb.ToString() : text;
    }

    private static string ExtractFences(string text)
    {
        var lines = text.Split('\n');
        var blocks = new List<List<string>>();
        var outsideLines = new List<string>();

        List<string>? currentBlock = null;
        string? currentTag = null;
        var inDoubleString = false;

        foreach (var line in lines)
        {
            var trimmed = line.TrimStart();
            if (!inDoubleString && trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                var afterTicks = trimmed[3..];
                // Three backticks that close again on the same line are inline code, not a fence.
                if (afterTicks.Contains("```", StringComparison.Ordinal))
                {
                    if (currentBlock != null)
                    {
                        currentBlock.Add(line);
                        UpdateDoubleStringState(line, ref inDoubleString);
                    }
                    else
                    {
                        outsideLines.Add(line);
                    }
                    continue;
                }

                if (currentBlock == null)
                {
                    // Opening fence
                    var spaceIdx = afterTicks.IndexOfAny(new[] { ' ', '\t' });
                    var tag = spaceIdx >= 0 ? afterTicks[..spaceIdx].Trim() : afterTicks.Trim();
                    var rest = spaceIdx >= 0 ? afterTicks[(spaceIdx + 1)..] : string.Empty;

                    currentTag = tag;
                    currentBlock = new List<string>();
                    if (!string.IsNullOrWhiteSpace(rest))
                    {
                        currentBlock.Add(rest);
                        UpdateDoubleStringState(rest, ref inDoubleString);
                    }
                }
                else
                {
                    // Closing fence
                    if (!string.Equals(currentTag, "openui-js", StringComparison.OrdinalIgnoreCase))
                    {
                        blocks.Add(currentBlock);
                    }
                    currentBlock = null;
                    currentTag = null;
                    inDoubleString = false;
                }
                continue;
            }

            if (currentBlock != null)
            {
                currentBlock.Add(line);
                UpdateDoubleStringState(line, ref inDoubleString);
            }
            else
            {
                outsideLines.Add(line);
                // Outside blocks, double-quoted string only shields a fence if opened on a statement line
                if (inDoubleString || StatementLineStart.IsMatch(line))
                {
                    UpdateDoubleStringState(line, ref inDoubleString);
                }
            }
        }

        // Unterminated block runs to end of text
        if (currentBlock != null && !string.Equals(currentTag, "openui-js", StringComparison.OrdinalIgnoreCase))
        {
            blocks.Add(currentBlock);
        }

        if (blocks.Count > 0)
        {
            // Check if a block's first code line (after comment lines) starts a statement
            var hasStatementBlock = blocks.Any(b =>
            {
                foreach (var l in b)
                {
                    var t = l.Trim();
                    if (t.Length == 0 || t.StartsWith("//", StringComparison.Ordinal) || t.StartsWith("#", StringComparison.Ordinal))
                        continue;
                    return StatementLineStart.IsMatch(t);
                }
                return false;
            });

            if (hasStatementBlock)
            {
                return string.Join("\n", blocks.Select(b => string.Join("\n", b)));
            }
        }

        // Otherwise if outside text holds a statement, return outside text
        if (outsideLines.Any(l => StatementLineStart.IsMatch(l.Trim())))
        {
            return string.Join("\n", outsideLines);
        }

        if (blocks.Count > 0)
        {
            return string.Join("\n", blocks.Select(b => string.Join("\n", b)));
        }

        return text;
    }

    private static void UpdateDoubleStringState(string line, ref bool inDoubleString)
    {
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (inDoubleString)
            {
                if (c == '\\') { i++; continue; }
                if (c == '"') inDoubleString = false;
            }
            else
            {
                if (c == '/' && i + 1 < line.Length && line[i + 1] == '/') break;
                if (c == '#') break;
                if (c == '"') inDoubleString = true;
            }
        }
    }

    public static string StripComments(string text)
    {
        var sb = new StringBuilder(text.Length);
        var inDouble = false;
        var inSingle = false;

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (inDouble)
            {
                sb.Append(c);
                if (c == '\\' && i + 1 < text.Length)
                {
                    sb.Append(text[++i]);
                }
                else if (c == '"')
                {
                    inDouble = false;
                }
                continue;
            }
            if (inSingle)
            {
                sb.Append(c);
                if (c == '\\' && i + 1 < text.Length)
                {
                    sb.Append(text[++i]);
                }
                else if (c == '\'')
                {
                    inSingle = false;
                }
                continue;
            }

            if (c == '"')
            {
                inDouble = true;
                sb.Append(c);
                continue;
            }
            if (c == '\'')
            {
                inSingle = true;
                sb.Append(c);
                continue;
            }

            if (c == '#' || (c == '/' && i + 1 < text.Length && text[i + 1] == '/'))
            {
                // Skip until newline
                while (i < text.Length && text[i] != '\n') i++;
                if (i < text.Length && text[i] == '\n') sb.Append('\n');
                continue;
            }

            sb.Append(c);
        }

        return sb.ToString();
    }
}
