using System.IO;

namespace FindIt.Indexing;

public static class PathNormalizer
{
    public static string NormalizeDisplay(string path)
    {
        var full = Path.GetFullPath(path);
        return full.Length > 3 ? full.TrimEnd('\\', '/') : full;
    }

    public static string ToCanonical(string path)
    {
        return NormalizeDisplay(path).ToLowerInvariant();
    }

    public static bool IsUncPath(string path)
    {
        return path.StartsWith(@"\\", StringComparison.Ordinal);
    }

    public static bool IsUnderRoot(string canonicalPath, string canonicalRoot)
    {
        if (canonicalPath.Equals(canonicalRoot, StringComparison.OrdinalIgnoreCase)) return true;
        var prefix = canonicalRoot.EndsWith('\\') ? canonicalRoot : canonicalRoot + "\\";
        return canonicalPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }
}
