using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using DocumentFormat.OpenXml.Wordprocessing;
using A = DocumentFormat.OpenXml.Drawing;

namespace FindIt.Extraction;

public static class OfficeOpenXmlExtractor
{
    public static bool IsSupported(string ext) =>
        ext.Equals("docx", StringComparison.OrdinalIgnoreCase) ||
        ext.Equals("pptx", StringComparison.OrdinalIgnoreCase) ||
        ext.Equals("xlsx", StringComparison.OrdinalIgnoreCase);

    public static ExtractionResult Extract(string filePath, string ext, CancellationToken ct)
    {
        var fi = new FileInfo(filePath);
        if (!fi.Exists) return new ExtractionResult(ExtractionOutcome.Failed, string.Empty, "FILE_NOT_FOUND");
        if (fi.Length == 0) return new ExtractionResult(ExtractionOutcome.Empty, string.Empty);

        long maxBytes = ext.Equals("pptx", StringComparison.OrdinalIgnoreCase)
            ? ExtractionLimits.MaxPdfOrPptxBytes
            : ExtractionLimits.MaxOfficeDocBytes;
        if (fi.Length > maxBytes)
        {
            return new ExtractionResult(ExtractionOutcome.SkippedTooLarge, string.Empty, "FILE_TOO_LARGE", "Exceeds Office document size limit.");
        }

        try
        {
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            string text = ext.ToLowerInvariant() switch
            {
                "docx" => ExtractDocx(fs, ct),
                "pptx" => ExtractPptx(fs, ct),
                "xlsx" => ExtractXlsx(fs, ct),
                _ => string.Empty
            };

            return string.IsNullOrWhiteSpace(text)
                ? new ExtractionResult(ExtractionOutcome.Empty, string.Empty)
                : new ExtractionResult(ExtractionOutcome.Success, text);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is OpenXmlPackageException or InvalidDataException or XmlException or FileFormatException)
        {
            // Encrypted Office files use OLE Compound Binary (not ZIP), throwing FileFormatException/InvalidDataException
            if (IsOleEncryptedHeader(filePath))
            {
                return new ExtractionResult(ExtractionOutcome.Encrypted, string.Empty, "ENCRYPTED_FILE", "Password-protected Office document.");
            }
            return new ExtractionResult(ExtractionOutcome.Failed, string.Empty, "CORRUPT_OFFICE", ex.Message);
        }
    }

    private static string ExtractDocx(Stream stream, CancellationToken ct)
    {
        using var doc = WordprocessingDocument.Open(stream, false);
        var body = doc.MainDocumentPart?.Document?.Body;
        if (body is null) return string.Empty;

        var sb = new StringBuilder();
        foreach (var para in body.Descendants<Paragraph>())
        {
            ct.ThrowIfCancellationRequested();
            var line = para.InnerText;
            if (!string.IsNullOrWhiteSpace(line))
            {
                AppendBounded(sb, line);
                if (sb.Length >= ExtractionLimits.MaxExtractedChars) break;
            }
        }
        return sb.ToString().Trim();
    }

    private static string ExtractPptx(Stream stream, CancellationToken ct)
    {
        using var pres = PresentationDocument.Open(stream, false);
        var presPart = pres.PresentationPart;
        if (presPart is null) return string.Empty;

        var sb = new StringBuilder();
        int slideCount = 0;

        foreach (var slidePart in presPart.SlideParts)
        {
            ct.ThrowIfCancellationRequested();
            if (++slideCount > ExtractionLimits.MaxPptxSlides) break;

            if (slidePart.Slide is null) continue;
            foreach (var txt in slidePart.Slide.Descendants<A.Text>())
            {
                if (!string.IsNullOrWhiteSpace(txt.Text))
                {
                    AppendBounded(sb, txt.Text);
                    if (sb.Length >= ExtractionLimits.MaxExtractedChars) break;
                }
            }

            if (slidePart.NotesSlidePart?.NotesSlide is not null)
            {
                foreach (var txt in slidePart.NotesSlidePart.NotesSlide.Descendants<A.Text>())
                {
                    if (!string.IsNullOrWhiteSpace(txt.Text))
                    {
                        AppendBounded(sb, txt.Text);
                        if (sb.Length >= ExtractionLimits.MaxExtractedChars) break;
                    }
                }
            }

            if (sb.Length >= ExtractionLimits.MaxExtractedChars) break;
        }
        return sb.ToString().Trim();
    }

    private static string ExtractXlsx(Stream stream, CancellationToken ct)
    {
        using var wb = SpreadsheetDocument.Open(stream, false);
        var wbPart = wb.WorkbookPart;
        if (wbPart is null) return string.Empty;

        var sharedStrings = wbPart.SharedStringTablePart?.SharedStringTable?
            .Elements<SharedStringItem>()
            .Select(s => s.InnerText)
            .ToArray() ?? [];

        var sb = new StringBuilder();
        int sheetCount = 0;
        int cellCount = 0;

        foreach (var sheet in wbPart.Workbook?.Descendants<Sheet>() ?? [])
        {
            ct.ThrowIfCancellationRequested();
            if (++sheetCount > ExtractionLimits.MaxXlsxSheets) break;
            if (sheet.Id?.Value is null) continue;
            if (wbPart.GetPartById(sheet.Id.Value) is not WorksheetPart wsPart) continue;

            if (!string.IsNullOrWhiteSpace(sheet.Name?.Value))
            {
                AppendBounded(sb, sheet.Name.Value);
            }

            using var reader = OpenXmlReader.Create(wsPart);
            while (reader.Read())
            {
                ct.ThrowIfCancellationRequested();
                if (reader.ElementType != typeof(Cell)) continue;
                if (++cellCount > ExtractionLimits.MaxXlsxCells) break;

                var cell = (Cell)reader.LoadCurrentElement()!;
                string? val = ReadCellText(cell, sharedStrings);
                if (!string.IsNullOrWhiteSpace(val))
                {
                    AppendBounded(sb, val);
                    if (sb.Length >= ExtractionLimits.MaxExtractedChars) break;
                }
            }

            if (sb.Length >= ExtractionLimits.MaxExtractedChars || cellCount > ExtractionLimits.MaxXlsxCells) break;
        }

        return sb.ToString().Trim();
    }

    private static string? ReadCellText(Cell cell, string[] sharedStrings)
    {
        string? raw = cell.CellValue?.InnerText ?? cell.InnerText;
        if (string.IsNullOrEmpty(raw)) return null;

        if (cell.DataType?.Value == CellValues.SharedString &&
            int.TryParse(raw, out int idx) &&
            idx >= 0 && idx < sharedStrings.Length)
        {
            return sharedStrings[idx];
        }
        return raw;
    }

    private static void AppendBounded(StringBuilder sb, string text)
    {
        int remaining = ExtractionLimits.MaxExtractedChars - sb.Length;
        if (remaining <= 0) return;
        if (text.Length >= remaining)
        {
            sb.Append(text.AsSpan(0, remaining));
        }
        else
        {
            sb.AppendLine(text);
        }
    }

    private static bool IsOleEncryptedHeader(string filePath)
    {
        try
        {
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            Span<byte> hdr = stackalloc byte[8];
            if (fs.Read(hdr) < 8) return false;
            // OLE2 magic: D0 CF 11 E0 A1 B1 1A E1
            return hdr[0] == 0xD0 && hdr[1] == 0xCF && hdr[2] == 0x11 && hdr[3] == 0xE0;
        }
        catch
        {
            return false;
        }
    }
}
