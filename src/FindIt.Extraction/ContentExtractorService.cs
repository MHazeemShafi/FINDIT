using System.IO;

namespace FindIt.Extraction;

public sealed class ContentExtractorService
{
    public static bool IsExtractableExtension(string ext) =>
        TextCodeExtractor.IsSupported(ext) ||
        ext.Equals("pdf", StringComparison.OrdinalIgnoreCase) ||
        OfficeOpenXmlExtractor.IsSupported(ext);

    public async Task<ExtractionResult> ExtractAsync(string filePath, string ext, CancellationToken outerCt)
    {
        if (!IsExtractableExtension(ext))
        {
            return new ExtractionResult(ExtractionOutcome.Unsupported, string.Empty, "UNSUPPORTED_FORMAT");
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(outerCt);
        timeoutCts.CancelAfter(ExtractionLimits.PerFileTimeout);

        try
        {
            return await Task.Run(() =>
            {
                var ct = timeoutCts.Token;
                if (ext.Equals("pdf", StringComparison.OrdinalIgnoreCase))
                {
                    return PdfExtractor.Extract(filePath, ct);
                }
                if (OfficeOpenXmlExtractor.IsSupported(ext))
                {
                    return OfficeOpenXmlExtractor.Extract(filePath, ext, ct);
                }
                return TextCodeExtractor.Extract(filePath, ext, ct);
            }, timeoutCts.Token);
        }
        catch (OperationCanceledException) when (!outerCt.IsCancellationRequested)
        {
            return new ExtractionResult(ExtractionOutcome.Timeout, string.Empty, "EXTRACTION_TIMEOUT", "Extraction exceeded 15s limit.");
        }
        catch (UnauthorizedAccessException)
        {
            return new ExtractionResult(ExtractionOutcome.PermissionDenied, string.Empty, "PERMISSION_DENIED", "Access denied.");
        }
        catch (IOException ex) when ((ex.HResult & 0xFFFF) is 32 or 33)
        {
            return new ExtractionResult(ExtractionOutcome.Locked, string.Empty, "FILE_LOCKED", "File is locked by another process.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new ExtractionResult(ExtractionOutcome.Failed, string.Empty, "EXTRACTION_ERROR", ex.Message);
        }
    }
}
