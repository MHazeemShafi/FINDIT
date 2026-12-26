using System.Collections.Concurrent;
using System.IO;
using System.Threading.Channels;
using FindIt.Core.Logging;
using FindIt.Storage.Models;
using FindIt.Storage.Repositories;

namespace FindIt.Indexing;

public sealed record IndexingStatusSnapshot(
    string State,
    long? ActiveLocationId,
    string? ActiveLocationName,
    long Discovered,
    long Processed,
    long Skipped,
    long Errors
);

public sealed class IndexingOrchestrator : IDisposable
{
    private readonly IndexedLocationRepository _locRepo;
    private readonly FileMetadataRepository _fileRepo;
    private readonly IndexingJobRepository _jobRepo;
    private readonly FilesystemDiscoveryScanner _scanner;
    private readonly WatcherCoordinator _watchers;
    private readonly ContentExtractionWorker? _extractionWorker;
    private readonly IAppLogger _logger;

    private readonly Channel<(long LocationId, string JobType)> _jobQueue =
        Channel.CreateUnbounded<(long, string)>();
    private readonly ConcurrentDictionary<long, byte> _queuedLocations = new();
    private readonly ManualResetEventSlim _pauseGate = new(true);
    private readonly CancellationTokenSource _shutdownCts = new();
    private CancellationTokenSource? _activeScanCts;
    private Timer? _reconciliationTimer;
    private Task? _workerTask;

    private IndexingStatusSnapshot _currentStatus = new("idle", null, null, 0, 0, 0, 0);
    public IndexingStatusSnapshot CurrentStatus => _currentStatus;

    public event Action<IndexingStatusSnapshot>? StatusChanged;

    public IndexingOrchestrator(
        IndexedLocationRepository locRepo,
        FileMetadataRepository fileRepo,
        IndexingJobRepository jobRepo,
        FilesystemDiscoveryScanner scanner,
        WatcherCoordinator watchers,
        IAppLogger logger,
        ContentExtractionWorker? extractionWorker = null)
    {
        _locRepo = locRepo;
        _fileRepo = fileRepo;
        _jobRepo = jobRepo;
        _scanner = scanner;
        _watchers = watchers;
        _extractionWorker = extractionWorker;
        _logger = logger;

        _watchers.ReconciliationRequested += locId => EnqueueScan(locId, "reconciliation");
        _watchers.FileUpserted += () => _extractionWorker?.TriggerPendingPump();
    }

    public async Task StartAsync()
    {
        _workerTask = Task.Run(ProcessQueueAsync);
        _extractionWorker?.Start(_pauseGate);

        var interrupted = await _jobRepo.RecoverInterruptedJobsAsync();
        var locations = await _locRepo.ListAsync();

        foreach (var loc in locations)
        {
            if (loc.Status != "paused")
            {
                _watchers.StartWatching(loc);
            }
            if (interrupted.Contains(loc.Id) && loc.Status != "paused")
            {
                EnqueueScan(loc.Id, "reconciliation");
            }
        }

        // Periodic reconciliation every 6 hours
        _reconciliationTimer = new Timer(_ => _ = EnqueueAllActiveAsync("reconciliation"), null, TimeSpan.FromHours(6), TimeSpan.FromHours(6));
    }

    public async Task<IndexedLocationRecord> AddLocationAsync(string rawPath, bool isFullDrive, IEnumerable<string>? exclusions = null)
    {
        if (PathNormalizer.IsUncPath(rawPath))
        {
            throw new InvalidOperationException("Network UNC shares are postponed from the MVP.");
        }

        var display = PathNormalizer.NormalizeDisplay(rawPath);
        var canonical = display.ToLowerInvariant();
        var record = await _locRepo.AddAsync(canonical, Path.GetFileName(display) is { Length: > 0 } name ? name : display, isFullDrive, exclusions);

        _watchers.StartWatching(record);
        EnqueueScan(record.Id, "initial");
        return record;
    }

    public async Task RemoveLocationAsync(long locationId)
    {
        _watchers.StopWatching(locationId);
        if (_currentStatus.ActiveLocationId == locationId)
        {
            _activeScanCts?.Cancel();
        }
        await _locRepo.RemoveAsync(locationId);
        await _jobRepo.LogEventAsync(null, "info", "LOCATION_REMOVED", $"Removed indexed location #{locationId}.");
    }

    public void EnqueueScan(long locationId, string jobType = "rescan")
    {
        if (_queuedLocations.TryAdd(locationId, 0))
        {
            _jobQueue.Writer.TryWrite((locationId, jobType));
        }
    }

    public async Task RebuildLocationAsync(long locationId)
    {
        await _fileRepo.ClearLocationFilesAsync(locationId);
        EnqueueScan(locationId, "rescan");
    }

    public void Pause()
    {
        _pauseGate.Reset();
        _currentStatus = _currentStatus with { State = "paused" };
        StatusChanged?.Invoke(_currentStatus);
    }

    public void Resume()
    {
        _pauseGate.Set();
        if (_currentStatus.ActiveLocationId.HasValue)
        {
            _currentStatus = _currentStatus with { State = "scanning" };
            StatusChanged?.Invoke(_currentStatus);
        }
    }

    public void CancelActive()
    {
        _pauseGate.Set();
        _activeScanCts?.Cancel();
    }

    private async Task EnqueueAllActiveAsync(string jobType)
    {
        var locations = await _locRepo.ListAsync();
        foreach (var loc in locations.Where(l => l.Status != "paused"))
        {
            EnqueueScan(loc.Id, jobType);
        }
    }

    private async Task ProcessQueueAsync()
    {
        await foreach (var (locId, jobType) in _jobQueue.Reader.ReadAllAsync(_shutdownCts.Token))
        {
            _queuedLocations.TryRemove(locId, out _);
            var location = await _locRepo.GetByIdAsync(locId, _shutdownCts.Token);
            if (location is null || location.Status == "paused") continue;

            _activeScanCts = CancellationTokenSource.CreateLinkedTokenSource(_shutdownCts.Token);
            try
            {
                await _scanner.ScanLocationAsync(location, jobType, _pauseGate, p =>
                {
                    _currentStatus = new IndexingStatusSnapshot(
                        _pauseGate.IsSet ? p.State : "paused",
                        p.LocationId,
                        p.LocationName,
                        p.Discovered,
                        p.Processed,
                        p.Skipped,
                        p.Errors);
                    StatusChanged?.Invoke(_currentStatus);
                }, _activeScanCts.Token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.Error("Orchestrator", "Unexpected worker error.", ex);
            }
            finally
            {
                _activeScanCts.Dispose();
                _activeScanCts = null;
            }

            _currentStatus = _currentStatus with { State = "idle", ActiveLocationId = null, ActiveLocationName = null };
            StatusChanged?.Invoke(_currentStatus);
            _extractionWorker?.TriggerPendingPump();
        }
    }

    public void Dispose()
    {
        _reconciliationTimer?.Dispose();
        _pauseGate.Set();
        _shutdownCts.Cancel();
        _activeScanCts?.Cancel();
        _jobQueue.Writer.TryComplete();
        try { _workerTask?.Wait(2000); } catch { /* ignore */ }
        _extractionWorker?.Dispose();
        _watchers.Dispose();
        _pauseGate.Dispose();
        _shutdownCts.Dispose();
    }
}
