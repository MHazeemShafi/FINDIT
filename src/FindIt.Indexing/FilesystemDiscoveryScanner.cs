using System.IO;
using System.Threading.Channels;
using FindIt.Core.Logging;
using FindIt.Extraction;
using FindIt.Storage.Models;
using FindIt.Storage.Repositories;

namespace FindIt.Indexing;

public sealed record ScanProgress(
    long JobId,
    long LocationId,
    string LocationName,
    string State,
    long Discovered,
    long Processed,
    long Skipped,
    long Errors
);

public sealed class FilesystemDiscoveryScanner
{
    private const int BatchSize = 300;
    private readonly FileMetadataRepository _fileRepo;
    private readonly IndexedLocationRepository _locRepo;
    private readonly IndexingJobRepository _jobRepo;
    private readonly ExclusionPolicy _policy;
    private readonly IAppLogger _logger;

    public FilesystemDiscoveryScanner(
        FileMetadataRepository fileRepo,
        IndexedLocationRepository locRepo,
        IndexingJobRepository jobRepo,
        ExclusionPolicy policy,
        IAppLogger logger)
    {
        _fileRepo = fileRepo;
        _locRepo = locRepo;
        _jobRepo = jobRepo;
        _policy = policy;
        _logger = logger;
    }

    public async Task ScanLocationAsync(
        IndexedLocationRecord location,
        string jobType,
        ManualResetEventSlim pauseGate,
        Action<ScanProgress> onProgress,
        CancellationToken ct)
    {
        var scanStartedUtc = DateTimeOffset.UtcNow;
        var scanStartedIso = scanStartedUtc.ToString("O");
        long scanStartedMs = scanStartedUtc.ToUnixTimeMilliseconds();

        long jobId = await _jobRepo.CreateJobAsync(location.Id, jobType, ct);
        await _locRepo.UpdateStatusAsync(location.Id, "scanning", scanStartedAt: scanStartedIso, ct: ct);

        long discovered = 0;
        long processed = 0;
        long skipped = 0;
        long errors = 0;

        var customExclusions = await _locRepo.GetExclusionsAsync(location.Id, ct);

        var channel = Channel.CreateBounded<FileMetadataRecord>(new BoundedChannelOptions(5000)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleWriter = true,
            SingleReader = true
        });

        var writerTask = Task.Run(async () =>
        {
            var batch = new List<FileMetadataRecord>(BatchSize);
            await foreach (var item in channel.Reader.ReadAllAsync(ct))
            {
                batch.Add(item);
                if (batch.Count >= BatchSize)
                {
                    await _fileRepo.UpsertBatchAsync(batch, ct);
                    processed += batch.Count;
                    batch.Clear();
                    onProgress(new ScanProgress(jobId, location.Id, location.DisplayName, "scanning", discovered, processed, skipped, errors));
                    await _jobRepo.UpdateJobProgressAsync(jobId, "running", discovered, processed, skipped, errors, false, ct);
                }
            }
            if (batch.Count > 0)
            {
                await _fileRepo.UpsertBatchAsync(batch, ct);
                processed += batch.Count;
                batch.Clear();
            }
        }, ct);

        try
        {
            if (!Directory.Exists(location.RootPath))
            {
                await _locRepo.UpdateStatusAsync(location.Id, "offline", lastError: "Folder is unavailable or disconnected.", ct: CancellationToken.None);
                await _jobRepo.LogEventAsync(location.Id, "warning", "LOCATION_OFFLINE", $"Location unavailable: {location.DisplayName}", ct: CancellationToken.None);
                channel.Writer.Complete();
                await writerTask;
                await _jobRepo.UpdateJobProgressAsync(jobId, "failed", discovered, processed, skipped, errors + 1, true, CancellationToken.None);
                return;
            }

            var visitedDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var queue = new Queue<DirectoryInfo>();
            queue.Enqueue(new DirectoryInfo(location.RootPath));

            var enumOpts = new EnumerationOptions
            {
                IgnoreInaccessible = true,
                ReturnSpecialDirectories = false,
                AttributesToSkip = FileAttributes.ReparsePoint
            };

            while (queue.Count > 0)
            {
                ct.ThrowIfCancellationRequested();
                pauseGate.Wait(ct);

                var dir = queue.Dequeue();
                var canonicalDir = PathNormalizer.ToCanonical(dir.FullName);
                if (!visitedDirs.Add(canonicalDir)) continue;

                // Record the directory itself (except root if desired, or include root subdirectories)
                if (!canonicalDir.Equals(location.RootPath, StringComparison.OrdinalIgnoreCase))
                {
                    var dirRecord = BuildMetadataRecord(dir, location.Id, scanStartedMs);
                    discovered++;
                    await channel.Writer.WriteAsync(dirRecord, ct);
                }

                IEnumerable<FileSystemInfo> entries;
                try
                {
                    entries = dir.EnumerateFileSystemInfos("*", enumOpts);
                }
                catch (UnauthorizedAccessException)
                {
                    errors++;
                    await _jobRepo.LogEventAsync(location.Id, "warning", "PERMISSION_DENIED", $"Access denied: {dir.Name}", ct: ct);
                    continue;
                }
                catch (Exception ex) when (ex is IOException or DirectoryNotFoundException)
                {
                    errors++;
                    _logger.Warn("Discovery", $"Skipped directory '{dir.Name}': {ex.Message}");
                    continue;
                }

                foreach (var entry in entries)
                {
                    ct.ThrowIfCancellationRequested();
                    pauseGate.Wait(ct);

                    try
                    {
                        if (entry is DirectoryInfo subDir)
                        {
                            if (_policy.ShouldExcludeDirectory(subDir, customExclusions))
                            {
                                skipped++;
                                continue;
                            }
                            queue.Enqueue(subDir);
                        }
                        else if (entry is FileInfo file)
                        {
                            if (_policy.ShouldExcludeFile(file, customExclusions))
                            {
                                skipped++;
                                continue;
                            }

                            var record = BuildMetadataRecord(file, location.Id, scanStartedMs);
                            discovered++;
                            await channel.Writer.WriteAsync(record, ct);
                        }
                    }
                    catch (UnauthorizedAccessException)
                    {
                        errors++;
                    }
                    catch (Exception ex) when (ex is IOException or FileNotFoundException)
                    {
                        errors++;
                    }
                }
            }

            channel.Writer.Complete();
            await writerTask;

            // Prune files in this location that were not seen during this completed scan
            int pruned = await _fileRepo.MarkAndPurgeMissingAsync(location.Id, scanStartedMs, ct);
            if (pruned > 0)
            {
                _logger.Info("Discovery", $"Reconciled {pruned} deleted/moved entries in {location.DisplayName}.");
            }

            var completedIso = DateTimeOffset.UtcNow.ToString("O");
            await _locRepo.UpdateStatusAsync(location.Id, "active", scanCompletedAt: completedIso, lastError: null, ct: ct);
            await _jobRepo.UpdateJobProgressAsync(jobId, "completed", discovered, processed, skipped, errors, true, ct);
            await _jobRepo.LogEventAsync(location.Id, "info", "SCAN_COMPLETED", $"Indexed {processed} items in {location.DisplayName} ({skipped} skipped, {errors} errors).", ct: ct);
            onProgress(new ScanProgress(jobId, location.Id, location.DisplayName, "completed", discovered, processed, skipped, errors));
        }
        catch (OperationCanceledException)
        {
            channel.Writer.TryComplete();
            try { await writerTask; } catch { /* ignore */ }
            await _locRepo.UpdateStatusAsync(location.Id, "active", ct: CancellationToken.None);
            await _jobRepo.UpdateJobProgressAsync(jobId, "cancelled", discovered, processed, skipped, errors, true, CancellationToken.None);
            onProgress(new ScanProgress(jobId, location.Id, location.DisplayName, "cancelled", discovered, processed, skipped, errors));
        }
        catch (Exception ex)
        {
            channel.Writer.TryComplete(ex);
            _logger.Error("Discovery", $"Scan failed for {location.DisplayName}.", ex);
            await _locRepo.UpdateStatusAsync(location.Id, "error", lastError: ex.Message, ct: CancellationToken.None);
            await _jobRepo.UpdateJobProgressAsync(jobId, "failed", discovered, processed, skipped, errors + 1, true, CancellationToken.None);
            await _jobRepo.LogEventAsync(location.Id, "error", "SCAN_FAILED", $"Scan failed in {location.DisplayName}: {ex.Message}", ct: CancellationToken.None);
            onProgress(new ScanProgress(jobId, location.Id, location.DisplayName, "failed", discovered, processed, skipped, errors + 1));
        }
    }

    public static FileMetadataRecord BuildMetadataRecord(FileSystemInfo info, long locationId, long indexedUtcMs)
    {
        bool isDir = info is DirectoryInfo;
        string displayPath = PathNormalizer.NormalizeDisplay(info.FullName);
        string canonicalPath = displayPath.ToLowerInvariant();
        string parentPath = Path.GetDirectoryName(displayPath) ?? displayPath;
        string ext = isDir ? string.Empty : FileTypeDetector.NormalizeExtension(info.Name);
        string category = FileTypeDetector.DetectCategory(isDir, ext);

        long size = 0;
        if (info is FileInfo fi)
        {
            try { size = fi.Length; } catch { size = 0; }
        }

        long? createdUtc = null;
        try { createdUtc = new DateTimeOffset(info.CreationTimeUtc, TimeSpan.Zero).ToUnixTimeMilliseconds(); } catch { /* ignore */ }

        long modifiedUtc = indexedUtcMs;
        try { modifiedUtc = new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero).ToUnixTimeMilliseconds(); } catch { /* ignore */ }

        string status;
        if (isDir || ExclusionPolicy.IsCloudOnlyPlaceholder(info.Attributes))
        {
            status = "indexed_metadata";
        }
        else if (ContentExtractorService.IsExtractableExtension(ext))
        {
            status = "queued";
        }
        else if (category == "image")
        {
            status = "indexed_metadata";
        }
        else
        {
            status = "unsupported";
        }

        return new FileMetadataRecord(
            Id: 0,
            CanonicalPath: canonicalPath,
            DisplayPath: displayPath,
            ParentPath: parentPath,
            FileName: info.Name,
            Extension: ext,
            Category: category,
            IsDirectory: isDir,
            SizeBytes: size,
            CreatedUtc: createdUtc,
            ModifiedUtc: modifiedUtc,
            LastIndexedUtc: indexedUtcMs,
            Attributes: (int)info.Attributes,
            LocationId: locationId,
            ContentStatus: status,
            ContentErrorCode: null,
            IsStale: false
        );
    }
}
