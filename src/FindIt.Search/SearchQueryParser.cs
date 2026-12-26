using System.Globalization;
using System.Text;

namespace FindIt.Search;

public static class SearchQueryParser
{
    public static ParsedQuery Parse(string? rawQuery)
    {
        string raw = rawQuery?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(raw))
        {
            return new ParsedQuery(raw, [], [], [], [], null, null, null, null, null, null, false);
        }

        var tokens = Tokenize(raw);
        var generalTerms = new List<string>();
        var nameTerms = new List<string>();
        var contentTerms = new List<string>();
        var exactPhrases = new List<string>();

        string? typeFilter = null;
        string? extFilter = null;
        string? locFilter = null;
        long? minSize = null;
        long? maxSize = null;
        long? modifiedAfter = null;
        bool favOnly = false;
        string? hint = null;

        foreach (var (text, isQuoted) in tokens)
        {
            if (isQuoted)
            {
                if (!string.IsNullOrWhiteSpace(text))
                {
                    exactPhrases.Add(text);
                }
                continue;
            }

            int colon = text.IndexOf(':');
            if (colon > 0 && colon < text.Length - 1)
            {
                string op = text[..colon].ToLowerInvariant();
                string val = text[(colon + 1)..].Trim('"');

                switch (op)
                {
                    case "type":
                        typeFilter = NormalizeType(val);
                        continue;
                    case "ext":
                        extFilter = val.TrimStart('.').ToLowerInvariant();
                        continue;
                    case "in":
                        locFilter = val;
                        continue;
                    case "name":
                        if (!string.IsNullOrWhiteSpace(val)) nameTerms.Add(val);
                        continue;
                    case "content":
                        if (!string.IsNullOrWhiteSpace(val))
                        {
                            if (val.Contains(' ')) exactPhrases.Add(val);
                            else contentTerms.Add(val);
                        }
                        continue;
                    case "is":
                        if (val.Equals("favorite", StringComparison.OrdinalIgnoreCase) ||
                            val.Equals("fav", StringComparison.OrdinalIgnoreCase))
                        {
                            favOnly = true;
                        }
                        continue;
                    case "size":
                        if (!TryParseSizeFilter(val, ref minSize, ref maxSize))
                        {
                            hint = $"Ignored invalid size filter '{val}'. Example: size:>10MB";
                        }
                        continue;
                    case "modified":
                        if (!TryParseModifiedFilter(val, out long ts))
                        {
                            hint = $"Ignored invalid date filter '{val}'. Example: modified:7d";
                        }
                        else
                        {
                            modifiedAfter = ts;
                        }
                        continue;
                    default:
                        // Unknown operator (e.g. http:8080) falls back cleanly to literal search term
                        generalTerms.Add(text);
                        continue;
                }
            }

            generalTerms.Add(text);
        }

        return new ParsedQuery(
            raw,
            generalTerms,
            nameTerms,
            contentTerms,
            exactPhrases,
            typeFilter,
            extFilter,
            locFilter,
            minSize,
            maxSize,
            modifiedAfter,
            favOnly,
            hint
        );
    }

    private static List<(string Text, bool IsQuoted)> Tokenize(string input)
    {
        var result = new List<(string, bool)>();
        var sb = new StringBuilder();
        bool inQuotes = false;
        bool currentWasQuoted = false;

        for (int i = 0; i < input.Length; i++)
        {
            char c = input[i];
            if (c == '\\' && i + 1 < input.Length && input[i + 1] == '"')
            {
                sb.Append('"');
                i++;
                continue;
            }
            if (c == '"')
            {
                if (inQuotes)
                {
                    inQuotes = false;
                    if (sb.Length > 0)
                    {
                        result.Add((sb.ToString(), currentWasQuoted));
                        sb.Clear();
                    }
                    currentWasQuoted = false;
                }
                else
                {
                    // Check if preceded by operator like content:"..."
                    if (sb.Length > 0 && sb[^1] == ':')
                    {
                        inQuotes = true;
                        currentWasQuoted = false;
                    }
                    else
                    {
                        if (sb.Length > 0)
                        {
                            result.Add((sb.ToString(), false));
                            sb.Clear();
                        }
                        inQuotes = true;
                        currentWasQuoted = true;
                    }
                }
                continue;
            }
            if (char.IsWhiteSpace(c) && !inQuotes)
            {
                if (sb.Length > 0)
                {
                    result.Add((sb.ToString(), currentWasQuoted));
                    sb.Clear();
                    currentWasQuoted = false;
                }
                continue;
            }
            sb.Append(c);
        }

        if (sb.Length > 0)
        {
            result.Add((sb.ToString(), currentWasQuoted));
        }
        return result;
    }

    private static string NormalizeType(string val) => val.ToLowerInvariant() switch
    {
        "pdf" or "doc" or "docx" or "ppt" or "pptx" or "xls" or "xlsx" or "docs" or "document" => "document",
        "code" or "src" or "dev" => "code",
        "txt" or "md" or "text" => "text",
        "img" or "image" or "images" or "pic" or "pictures" => "image",
        "dir" or "folder" or "folders" => "folder",
        _ => val.ToLowerInvariant()
    };

    private static bool TryParseSizeFilter(string val, ref long? minSize, ref long? maxSize)
    {
        if (string.IsNullOrWhiteSpace(val)) return false;
        bool isGt = val.StartsWith('>');
        bool isLt = val.StartsWith('<');
        string numPart = (isGt || isLt) ? val[1..] : val;

        long multiplier = 1;
        if (numPart.EndsWith("GB", StringComparison.OrdinalIgnoreCase)) { multiplier = 1024L * 1024 * 1024; numPart = numPart[..^2]; }
        else if (numPart.EndsWith("MB", StringComparison.OrdinalIgnoreCase)) { multiplier = 1024L * 1024; numPart = numPart[..^2]; }
        else if (numPart.EndsWith("KB", StringComparison.OrdinalIgnoreCase)) { multiplier = 1024L; numPart = numPart[..^2]; }
        else if (numPart.EndsWith("B", StringComparison.OrdinalIgnoreCase)) { multiplier = 1L; numPart = numPart[..^1]; }

        if (!double.TryParse(numPart, NumberStyles.Float, CultureInfo.InvariantCulture, out double amount) || amount < 0)
        {
            return false;
        }

        long bytes = (long)(amount * multiplier);
        if (isLt) maxSize = bytes;
        else minSize = bytes;
        return true;
    }

    private static bool TryParseModifiedFilter(string val, out long utcMs)
    {
        utcMs = 0;
        var now = DateTimeOffset.UtcNow;
        if (val.Equals("today", StringComparison.OrdinalIgnoreCase))
        {
            utcMs = new DateTimeOffset(now.Date, TimeSpan.Zero).ToUnixTimeMilliseconds();
            return true;
        }
        if (val.Equals("yesterday", StringComparison.OrdinalIgnoreCase))
        {
            utcMs = new DateTimeOffset(now.Date.AddDays(-1), TimeSpan.Zero).ToUnixTimeMilliseconds();
            return true;
        }
        if (val.Length >= 2 && int.TryParse(val[..^1], out int n) && n > 0)
        {
            char unit = char.ToLowerInvariant(val[^1]);
            DateTimeOffset dt = unit switch
            {
                'd' => now.AddDays(-n),
                'w' => now.AddDays(-7 * n),
                'm' => now.AddMonths(-n),
                'y' => now.AddYears(-n),
                _ => DateTimeOffset.MinValue
            };
            if (dt != DateTimeOffset.MinValue)
            {
                utcMs = dt.ToUnixTimeMilliseconds();
                return true;
            }
        }
        if (DateTimeOffset.TryParse(val, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
        {
            utcMs = parsed.ToUnixTimeMilliseconds();
            return true;
        }
        return false;
    }
}
