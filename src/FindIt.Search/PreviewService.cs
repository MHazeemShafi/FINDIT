using FindIt.Extraction;
using FindIt.Storage.Repositories;

namespace FindIt.Search;

public sealed class PreviewService
{
    private const int CompactCharLimit = 2_000;
    private const int ExpandedCharLimit = 100_000;

    private readonly FileMetadataRepository _fileRepo;
    private readonly FileContentRepository _contentRepo;
    private readonly FavoritesRepository _favRepo;
    private readonly ContentExtractorService _extractor;

    public PreviewService(
        FileMetadataRepository fileRepo,
        FileContentRepository contentRepo,
        FavoritesRepository favRepo,
        ContentExtractorService extractor)
    {
        _fileRepo = fileRepo;
        _contentRepo = contentRepo;
        _favRepo = favRepo;
        _extractor = extractor;
    }

    public async Task<PreviewPayload?> LoadPreviewAsync(
        long fileId,
        string mode,
        IReadOnlyList<string> queryTerms,
        CancellationToken ct = default)
    {
        var file = await _fileRepo.GetByIdAsync(fileId, ct);
        if (file is null) return null;

        var favIds = await _favRepo.GetFavoriteIdsAsync(ct);
        bool isFav = favIds.Contains(fileId);

        if (file.IsDirectory)
        {
            return new PreviewPayload(
                file.Id, file.FileName, file.DisplayPath, file.Category, file.Extension,
                file.SizeBytes, file.ModifiedUtc, file.ContentStatus, isFav,
                "unsupported", string.Empty, false, [],
                "Folder preview is metadata-only. Use Open Folder to inspect contents.");
        }

        if (file.Category == "image")
        {
            return new PreviewPayload(
                file.Id, file.FileName, file.DisplayPath, file.Category, file.Extension,
                file.SizeBytes, file.ModifiedUtc, file.ContentStatus, isFav,
                "unsupported", string.Empty, false, [],
                "Image preview is metadata-only in this release (OCR/visual preview postponed). Use Open Original to view.");
        }

        var content = await _contentRepo.GetByFileIdAsync(fileId, ct);
        string? text = content?.ExtractedText;

        // If extraction hasn't finished yet for a supported format, extract read-only on demand
        if (text is null && ContentExtractorService.IsExtractableExtension(file.Extension))
        {
            var res = await _extractor.ExtractAsync(file.DisplayPath, file.Extension, ct);
            if (res.Outcome == ExtractionOutcome.Success)
            {
                text = res.Text;
            }
            else if (res.Outcome == ExtractionOutcome.Empty)
            {
                return new PreviewPayload(
                    file.Id, file.FileName, file.DisplayPath, file.Category, file.Extension,
                    file.SizeBytes, file.ModifiedUtc, file.ContentStatus, isFav,
                    "text", "(Empty document)", false, [], null);
            }
            else
            {
                return new PreviewPayload(
                    file.Id, file.FileName, file.DisplayPath, file.Category, file.Extension,
                    file.SizeBytes, file.ModifiedUtc, file.ContentStatus, isFav,
                    "error", string.Empty, false, [],
                    res.ErrorMessage ?? "Could not extract preview text from this file.");
            }
        }

        if (text is null)
        {
            return new PreviewPayload(
                file.Id, file.FileName, file.DisplayPath, file.Category, file.Extension,
                file.SizeBytes, file.ModifiedUtc, file.ContentStatus, isFav,
                "unsupported", string.Empty, false, [],
                $"Preview is not supported for '.{file.Extension}' files. Use Open Original.");
        }

        int cap = mode.Equals("expanded", StringComparison.OrdinalIgnoreCase) ? ExpandedCharLimit : CompactCharLimit;
        bool truncated = text.Length > cap;
        string slice = truncated ? text[..cap] : text;
        var matches = FindMatchSpans(slice, queryTerms);

        return new PreviewPayload(
            file.Id, file.FileName, file.DisplayPath, file.Category, file.Extension,
            file.SizeBytes, file.ModifiedUtc, file.ContentStatus, isFav,
            "text", slice, truncated, matches, null);
    }

    private static IReadOnlyList<PreviewMatchSpan> FindMatchSpans(string text, IReadOnlyList<string> terms)
    {
        var spans = new List<PreviewMatchSpan>();
        if (string.IsNullOrEmpty(text) || terms.Count == 0) return spans;

        foreach (var term in terms)
        {
            if (string.IsNullOrWhiteSpace(term)) continue;
            int idx = 0;
            while ((idx = text.IndexOf(term, idx, StringComparison.OrdinalIgnoreCase)) >= 0)
            {
                spans.Add(new PreviewMatchSpan(idx, term.Length));
                idx += term.Length;
                if (spans.Count >= 500) break;
            }
        }

        spans.Sort((a, b) => a.Start.CompareTo(b.Start));
        return spans;
    }
}
