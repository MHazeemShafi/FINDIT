using System.Collections.Concurrent;
using System.IO;
using FindIt.Core.Logging;
using FindIt.Storage.Models;
using FindIt.Storage.Repositories;

namespace FindIt.Indexing;

public sealed class WatcherCoordinator : IDisposable
{
    private readonly FileMetadataRepository _fileRepo;
    private readonly IndexedLocationRepository _locRepo;
    private readonly IndexingJobRepository _jobRepo;
    private readonly ExclusionPolicy _policy;
    private readonly IAppLogger _logger;

    private readonly ConcurrentDictionary<long, FileSystemWatcher> _watchers = new();
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _debounceTokens = new(StringComparer.OrdinalIgnoreCase);

    public event Action<long>? ReconciliationRequested;
    public event Action? FileUpserted;

    public WatcherCoordinator(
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

    public void StartWatching(IndexedLocationRecord location)
    {
        StopWatching(location.Id);
        if (!Directory.Exists(location.RootPath)) return;

        try
        {
            var watcher = new FileSystemWatcher(location.RootPath)
            {
                IncludeSubdirectories = true,
                InternalBufferSize = 64 * 1024,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size
            };

            watcher.Created += (_, e) => ScheduleUpsert(location.Id, e.FullPath);
            watcher.Changed += (_, e) => ScheduleUpsert(location.Id, e.FullPath);
            watcher.Deleted += (_, e) => _ = HandleDeleteAsync(e.FullPath);
            watcher.Renamed += (_, e) => _ = HandleRenameAsync(location.Id, e.OldFullPath, e.FullPath);
            watcher.Error += (_, e) => HandleWatcherError(location, e.GetException());

            watcher.EnableRaisingEvents = true;
            _watchers[location.Id] = watcher;
            _logger.Info("Watcher", $"Started FileSystemWatcher on {location.DisplayName}");
        }
        catch (Exception ex)
        {
            _logger.Warn("Watcher", $"Failed to watch {location.DisplayName}: {ex.Message}");
        }
    }

    public void StopWatching(long locationId)
    {
        if (_watchers.TryRemove(locationId, out var w))
        {
            w.EnableRaisingEvents = false;
            w.Dispose();
        }
    }

    private void ScheduleUpsert(long locationId, string fullPath)
    {
        var canonical = PathNormalizer.ToCanonical(fullPath);
        if (_debounceTokens.TryRemove(canonical, out var existing))
        {
            existing.Cancel();
            existing.Dispose();
        }

        var cts = new CancellationTokenSource();
        _debounceTokens[canonical] = cts;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(500, cts.Token);
                _debounceTokens.TryRemove(canonical, out _);

                var exclusions = await _locRepo.GetExclusionsAsync(locationId, cts.Token);
                if (Directory.Exists(fullPath))
                {
                    var dir = new DirectoryInfo(fullPath);
                    if (_policy.ShouldExcludeDirectory(dir, exclusions)) return;
                    var rec = FilesystemDiscoveryScanner.BuildMetadataRecord(dir, locationId, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                    await _fileRepo.UpsertBatchAsync([rec], cts.Token);
                }
                else if (File.Exists(fullPath))
                {
                    var file = new FileInfo(fullPath);
                    if (_policy.ShouldExcludeFile(file, exclusions)) return;
                    var rec = FilesystemDiscoveryScanner.BuildMetadataRecord(file, locationId, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                    await _fileRepo.UpsertBatchAsync([rec], cts.Token);
                    FileUpserted?.Invoke();
                }
            }
            catch (OperationCanceledException) { /* debounced */ }
            catch (Exception ex)
            {
                _logger.Warn("Watcher", $"Incremental update failed for path: {ex.Message}");
            }
        });
    }

    private async Task HandleDeleteAsync(string fullPath)
    {
        try
        {
            var canonical = PathNormalizer.ToCanonical(fullPath);
            await _fileRepo.DeleteByPathOrPrefixAsync(canonical);
        }
        catch (Exception ex)
        {
            _logger.Warn("Watcher", $"Delete handling failed: {ex.Message}");
        }
    }

    private async Task HandleRenameAsync(long locationId, string oldPath, string newPath)
    {
        try
        {
            var oldCanonical = PathNormalizer.ToCanonical(oldPath);
            var newDisplay = PathNormalizer.NormalizeDisplay(newPath);
            var newCanonical = newDisplay.ToLowerInvariant();
            var newParent = Path.GetDirectoryName(newDisplay) ?? newDisplay;
            var newName = Path.GetFileName(newDisplay);
            bool isDir = Directory.Exists(newDisplay);
            var newExt = isDir ? string.Empty : FileTypeDetector.NormalizeExtension(newName);
            var newCat = FileTypeDetector.DetectCategory(isDir, newExt);

            await _fileRepo.RenameAsync(oldCanonical, newCanonical, newDisplay, newParent, newName, newExt, newCat);

            if (isDir)
            {
                // Reconcile directory children paths cleanly
                ReconciliationRequested?.Invoke(locationId);
            }
        }
        catch (Exception ex)
        {
            _logger.Warn("Watcher", $"Rename handling failed: {ex.Message}");
        }
    }

    private void HandleWatcherError(IndexedLocationRecord location, Exception ex)
    {
        _logger.Warn("Watcher", $"Buffer overflow or watcher error on {location.DisplayName}: {ex.Message}");
        _ = _jobRepo.LogEventAsync(location.Id, "warning", "WATCHER_OVERFLOW", $"Watcher overflow on {location.DisplayName}; scheduling reconciliation.");
        StartWatching(location);
        ReconciliationRequested?.Invoke(location.Id);
    }

    public void Dispose()
    {
        foreach (var kv in _watchers)
        {
            kv.Value.EnableRaisingEvents = false;
            kv.Value.Dispose();
        }
        _watchers.Clear();
        foreach (var kv in _debounceTokens)
        {
            kv.Value.Cancel();
            kv.Value.Dispose();
        }
        _debounceTokens.Clear();
    }
}
