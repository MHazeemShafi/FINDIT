namespace FindIt.Search;

public sealed record ParsedQuery(
    string RawQuery,
    IReadOnlyList<string> GeneralTerms,
    IReadOnlyList<string> NameTerms,
    IReadOnlyList<string> ContentTerms,
    IReadOnlyList<string> ExactPhrases,
    string? TypeFilter,
    string? ExtensionFilter,
    string? LocationFilter,
    long? MinSizeBytes,
    long? MaxSizeBytes,
    long? ModifiedAfterUtcMs,
    bool FavoritesOnly,
    string? ParseHint = null
)
{
    public bool HasAnyFilters =>
        TypeFilter is not null ||
        ExtensionFilter is not null ||
        LocationFilter is not null ||
        MinSizeBytes.HasValue ||
        MaxSizeBytes.HasValue ||
        ModifiedAfterUtcMs.HasValue ||
        FavoritesOnly;

    public bool IsEmpty =>
        GeneralTerms.Count == 0 &&
        NameTerms.Count == 0 &&
        ContentTerms.Count == 0 &&
        ExactPhrases.Count == 0 &&
        !HasAnyFilters;
}

public sealed record SnippetSegment(string Text, bool IsMatch);

public sealed record SearchResultItem(
    long FileId,
    string FileName,
    string DisplayPath,
    string ParentPath,
    string Extension,
    string Category,
    bool IsDirectory,
    long SizeBytes,
    long ModifiedUtc,
    string ContentStatus,
    bool IsFavorite,
    int MatchTier,
    double Score,
    string MatchExplanation,
    IReadOnlyList<SnippetSegment> NameHighlights,
    IReadOnlyList<SnippetSegment> ContentSnippet
);

public sealed record SearchResultPayload(
    long QueryId,
    IReadOnlyList<SearchResultItem> Results,
    int TotalMatched,
    double DurationMs,
    string? ParseHint
);

public sealed record PreviewMatchSpan(int Start, int Length);

public sealed record PreviewPayload(
    long FileId,
    string FileName,
    string DisplayPath,
    string Category,
    string Extension,
    long SizeBytes,
    long ModifiedUtc,
    string ContentStatus,
    bool IsFavorite,
    string PreviewKind, // text | image | unsupported | error
    string Text,
    bool Truncated,
    IReadOnlyList<PreviewMatchSpan> Matches,
    string? FallbackReason
);
