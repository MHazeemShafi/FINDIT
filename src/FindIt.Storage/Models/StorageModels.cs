namespace FindIt.Storage.Models;

public sealed record IndexedLocationRecord(
    long Id,
    string RootPath,
    string DisplayName,
    bool IsFullDrive,
    string Status,
    string? LastScanStartedAt,
    string? LastScanCompletedAt,
    string? LastError,
    string CreatedAt,
    long FileCount = 0
);

public sealed record FileMetadataRecord(
    long Id,
    string CanonicalPath,
    string DisplayPath,
    string ParentPath,
    string FileName,
    string Extension,
    string Category,
    bool IsDirectory,
    long SizeBytes,
    long? CreatedUtc,
    long ModifiedUtc,
    long LastIndexedUtc,
    int Attributes,
    long? LocationId,
    string ContentStatus,
    string? ContentErrorCode,
    bool IsStale
);

public sealed record FilesQuery(
    long? LocationId = null,
    string? Category = null,
    string SortBy = "modified",
    string SortDir = "desc",
    int Offset = 0,
    int Limit = 100
);

public sealed record FilesQueryResult(
    IReadOnlyList<FileMetadataRecord> Items,
    long TotalCount
);

public sealed record IndexingJobRecord(
    long Id,
    long? LocationId,
    string JobType,
    string State,
    long DiscoveredCount,
    long ProcessedCount,
    long SkippedCount,
    long ErrorCount,
    string StartedAt,
    string? FinishedAt
);

public sealed record IndexingEventRecord(
    long Id,
    long? LocationId,
    long? FileId,
    string Severity,
    string Code,
    string Message,
    string CreatedAt
);

public sealed record HomeStatsSnapshot(
    long TotalIndexedFiles,
    int IndexedLocationsCount,
    long ContentIndexedFiles,
    long PendingExtractionFiles,
    long FailedExtractionFiles,
    string IndexingState,
    string? LastScanCompletedAt,
    IReadOnlyList<IndexingEventRecord> RecentEvents
);
