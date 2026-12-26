using System.IO;
using System.Text;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Exceptions;

namespace FindIt.Extraction;

public static class PdfExtractor
{
    public static ExtractionResult Extract(string filePath, CancellationToken ct)
    {
        var fi = new FileInfo(filePath);
        if (!fi.Exists) return new ExtractionResult(ExtractionOutcome.Failed, string.Empty, "FILE_NOT_FOUND");
        if (fi.Length == 0) return new ExtractionResult(ExtractionOutcome.Empty, string.Empty);
        if (fi.Length > ExtractionLimits.MaxPdfOrPptxBytes)
        {
            return new ExtractionResult(ExtractionOutcome.SkippedTooLarge, string.Empty, "FILE_TOO_LARGE", "Exceeds 50 MB PDF limit.");
        }

        try
        {
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var doc = PdfDocument.Open(fs, new ParsingOptions { UseLenientParsing = true });

            var sb = new StringBuilder();
            int pagesProcessed = 0;

            foreach (var page in doc.GetPages())
            {
                ct.ThrowIfCancellationRequested();
                if (++pagesProcessed > ExtractionLimits.MaxPdfPages) break;

                string pageText = page.Text;
                if (!string.IsNullOrWhiteSpace(pageText))
                {
                    int remaining = ExtractionLimits.MaxExtractedChars - sb.Length;
                    if (remaining <= 0) break;
                    if (pageText.Length > remaining)
                    {
                        sb.Append(pageText.AsSpan(0, remaining));
                        break;
                    }
                    sb.AppendLine(pageText);
                }
            }

            string text = sb.ToString().Trim();
            return string.IsNullOrEmpty(text)
                ? new ExtractionResult(ExtractionOutcome.Empty, string.Empty)
                : new ExtractionResult(ExtractionOutcome.Success, text);
        }
        catch (PdfDocumentEncryptedException)
        {
            return new ExtractionResult(ExtractionOutcome.Encrypted, string.Empty, "ENCRYPTED_FILE", "Password-protected PDF.");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new ExtractionResult(ExtractionOutcome.Failed, string.Empty, "CORRUPT_PDF", ex.Message);
        }
    }
}
