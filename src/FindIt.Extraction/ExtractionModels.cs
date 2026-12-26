namespace FindIt.Extraction;

public static class ExtractionLimits
{
    public const int MaxExtractedChars = 500_000;
    public const long MaxTextFileBytes = 10L * 1024 * 1024;   // 10 MB
    public const long MaxOfficeDocBytes = 25L * 1024 * 1024;  // 25 MB (DOCX / XLSX)
    public const long MaxPdfOrPptxBytes = 50L * 1024 * 1024;  // 50 MB (PDF / PPTX)
    public const int MaxPdfPages = 500;
    public const int MaxPptxSlides = 300;
    public const int MaxXlsxSheets = 50;
    public const int MaxXlsxCells = 100_000;
    public static readonly TimeSpan PerFileTimeout = TimeSpan.FromSeconds(15);
}

public enum ExtractionOutcome
{
    Success,
    Unsupported,
    SkippedTooLarge,
    Empty,
    Encrypted,
    PermissionDenied,
    Locked,
    Timeout,
    Failed
}

public sealed record ExtractionResult(
    ExtractionOutcome Outcome,
    string Text,
    string? ErrorCode = null,
    string? ErrorMessage = null
)
{
    public string ToContentStatus() => Outcome switch
    {
        ExtractionOutcome.Success => "indexed_content",
        ExtractionOutcome.Empty => "indexed_content",
        ExtractionOutcome.Unsupported => "unsupported",
        ExtractionOutcome.SkippedTooLarge => "skipped",
        ExtractionOutcome.PermissionDenied => "permission_denied",
        _ => "failed"
    };
}
