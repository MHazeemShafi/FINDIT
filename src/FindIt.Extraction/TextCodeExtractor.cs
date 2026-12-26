using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace FindIt.Extraction;

public static partial class TextCodeExtractor
{
    private static readonly HashSet<string> SupportedExts = new(StringComparer.OrdinalIgnoreCase)
    {
        "txt", "md", "markdown", "log", "csv", "tsv",
        "html", "htm", "css", "scss", "js", "jsx", "ts", "tsx", "json", "xml",
        "py", "java", "c", "cpp", "cc", "h", "hpp", "cs", "sql"
    };

    public static bool IsSupported(string ext) => SupportedExts.Contains(ext);

    public static ExtractionResult Extract(string filePath, string ext, CancellationToken ct)
    {
        var fi = new FileInfo(filePath);
        if (!fi.Exists) return new ExtractionResult(ExtractionOutcome.Failed, string.Empty, "FILE_NOT_FOUND");
        if (fi.Length == 0) return new ExtractionResult(ExtractionOutcome.Empty, string.Empty);
        if (fi.Length > ExtractionLimits.MaxTextFileBytes)
        {
            return new ExtractionResult(ExtractionOutcome.SkippedTooLarge, string.Empty, "FILE_TOO_LARGE", "Exceeds 10 MB text limit.");
        }

        using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

        // Detect binary files disguised with text extensions (NUL bytes in first 8 KB)
        Span<byte> probe = stackalloc byte[Math.Min(8192, (int)fi.Length)];
        int read = fs.Read(probe);
        if (probe[..read].Contains((byte)0))
        {
            // Check if UTF-16 BOM; otherwise treat as binary
            bool isUtf16Bom = read >= 2 && ((probe[0] == 0xFF && probe[1] == 0xFE) || (probe[0] == 0xFE && probe[1] == 0xFF));
            if (!isUtf16Bom)
            {
                return new ExtractionResult(ExtractionOutcome.Unsupported, string.Empty, "BINARY_CONTENT", "Binary NUL bytes detected.");
            }
        }

        fs.Position = 0;
        using var reader = new StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 16384);
        var sb = new StringBuilder();
        char[] buffer = new char[8192];

        while (sb.Length < ExtractionLimits.MaxExtractedChars)
        {
            ct.ThrowIfCancellationRequested();
            int charsRead = reader.Read(buffer, 0, Math.Min(buffer.Length, ExtractionLimits.MaxExtractedChars - sb.Length));
            if (charsRead == 0) break;
            sb.Append(buffer, 0, charsRead);
        }

        string text = sb.ToString();
        if (ext.Equals("html", StringComparison.OrdinalIgnoreCase) || ext.Equals("htm", StringComparison.OrdinalIgnoreCase))
        {
            text = StripHtmlToPlainText(text);
        }

        return string.IsNullOrWhiteSpace(text)
            ? new ExtractionResult(ExtractionOutcome.Empty, string.Empty)
            : new ExtractionResult(ExtractionOutcome.Success, text);
    }

    private static string StripHtmlToPlainText(string html)
    {
        var noScripts = ScriptStyleRegex().Replace(html, " ");
        var noTags = TagRegex().Replace(noScripts, " ");
        return System.Net.WebUtility.HtmlDecode(WhitespaceRegex().Replace(noTags, " ")).Trim();
    }

    [GeneratedRegex(@"<(script|style)[^>]*>[\s\S]*?</\1>", RegexOptions.IgnoreCase)]
    private static partial Regex ScriptStyleRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
