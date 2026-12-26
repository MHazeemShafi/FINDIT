using System.IO;

namespace FindIt.Indexing;

public sealed class ExclusionPolicy
{
    private const int FileAttributeRecallOnOpen = 0x00040000;
    private const int FileAttributeRecallOnDataAccess = 0x00400000;

    private static readonly HashSet<string> DefaultExcludedFolderNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "$Recycle.Bin",
        "System Volume Information",
        "Windows",
        "node_modules",
        "__pycache__",
        ".venv",
        "obj"
    };

    public bool IncludeHidden { get; set; } = false;
    public bool IncludeSystem { get; set; } = false;

    public bool ShouldExcludeDirectory(DirectoryInfo dir, IReadOnlyList<string> customExclusions)
    {
        if ((dir.Attributes & FileAttributes.ReparsePoint) != 0) return true;
        if (!IncludeSystem && (dir.Attributes & FileAttributes.System) != 0) return true;
        if (!IncludeHidden && (dir.Attributes & FileAttributes.Hidden) != 0) return true;
        if (DefaultExcludedFolderNames.Contains(dir.Name)) return true;

        var fullLower = dir.FullName.ToLowerInvariant();
        if (fullLower.Contains(@"\.git\objects") || fullLower.Contains(@"\bin\debug") || fullLower.Contains(@"\bin\release"))
        {
            return true;
        }

        foreach (var ex in customExclusions)
        {
            if (string.IsNullOrWhiteSpace(ex)) continue;
            var trimmed = ex.Trim();
            if (dir.Name.Equals(trimmed, StringComparison.OrdinalIgnoreCase) ||
                fullLower.Equals(trimmed.ToLowerInvariant(), StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public bool ShouldExcludeFile(FileInfo file, IReadOnlyList<string> customExclusions)
    {
        if ((file.Attributes & FileAttributes.ReparsePoint) != 0) return true;
        if (!IncludeSystem && (file.Attributes & FileAttributes.System) != 0) return true;
        if (!IncludeHidden && (file.Attributes & FileAttributes.Hidden) != 0) return true;

        var name = file.Name;
        if (name.StartsWith("~$", StringComparison.Ordinal) ||
            name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) ||
            name.EndsWith(".crdownload", StringComparison.OrdinalIgnoreCase) ||
            name.EndsWith(".part", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        foreach (var ex in customExclusions)
        {
            if (!string.IsNullOrWhiteSpace(ex) && name.Equals(ex.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsCloudOnlyPlaceholder(FileAttributes attributes)
    {
        int raw = (int)attributes;
        return (attributes & FileAttributes.Offline) != 0 ||
               (raw & FileAttributeRecallOnDataAccess) != 0 ||
               (raw & FileAttributeRecallOnOpen) != 0;
    }
}
