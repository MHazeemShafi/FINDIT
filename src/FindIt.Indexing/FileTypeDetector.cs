namespace FindIt.Indexing;

public static class FileTypeDetector
{
    private static readonly HashSet<string> DocumentExts = new(StringComparer.OrdinalIgnoreCase)
    {
        "pdf", "docx", "pptx", "xlsx", "doc", "ppt", "xls", "odt", "odp", "ods", "rtf"
    };

    private static readonly HashSet<string> TextExts = new(StringComparer.OrdinalIgnoreCase)
    {
        "txt", "md", "markdown", "log", "csv", "tsv", "ini", "cfg", "conf", "env"
    };

    private static readonly HashSet<string> CodeExts = new(StringComparer.OrdinalIgnoreCase)
    {
        "html", "htm", "css", "scss", "js", "jsx", "ts", "tsx", "json", "xml", "yaml", "yml",
        "py", "java", "c", "cpp", "cc", "h", "hpp", "cs", "go", "rs", "sql", "sh", "ps1"
    };

    private static readonly HashSet<string> ImageExts = new(StringComparer.OrdinalIgnoreCase)
    {
        "png", "jpg", "jpeg", "webp", "gif", "svg", "bmp", "ico", "tiff"
    };

    public static string NormalizeExtension(string fileNameOrExt)
    {
        if (string.IsNullOrEmpty(fileNameOrExt)) return string.Empty;
        var ext = System.IO.Path.GetExtension(fileNameOrExt);
        return string.IsNullOrEmpty(ext) ? string.Empty : ext.TrimStart('.').ToLowerInvariant();
    }

    public static string DetectCategory(bool isDirectory, string extension)
    {
        if (isDirectory) return "folder";
        if (string.IsNullOrEmpty(extension)) return "other";
        if (DocumentExts.Contains(extension)) return "document";
        if (TextExts.Contains(extension)) return "text";
        if (CodeExts.Contains(extension)) return "code";
        if (ImageExts.Contains(extension)) return "image";
        return "other";
    }
}
