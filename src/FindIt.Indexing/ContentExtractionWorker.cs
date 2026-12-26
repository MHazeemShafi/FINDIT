using System.Collections.Concurrent;
using System.Threading.Channels;
using FindIt.Core.Logging;
using FindIt.Extraction;
using FindIt.Storage.Repositories;

namespace FindIt.Indexing;

public sealed class ContentExtractionWorker : IDisposable
{
    private const int WriteBatchSize = 40;
    private readonly FileMetadataRepository _fileRepo;
    private readonly FileContentRepository _contentRepo;
    private readonly IndexingJobRepository _jobRepo;
    private readonly ContentExtractorService _extractor;
    private readonly IAppLogger _logger;

    private readonly Channel<long> _queue = Channel.CreateBounded<long>(new BoundedChannelOptions(10_000)
    {
        FullMode = BoundedChannelFullMode.Wait
    });
    private readonly Channel<ExtractedContentBatchItem> _writeQueue = Channel.CreateBounded<ExtractedContentBatchItem>(new BoundedChannelOptions(2_000)
    {
        FullMode = BoundedChannelFullMode.Wait
    });
    private readonly ConcurrentDictionary<long, byte> _inFlight = new();
    private readonly CancellationTokenSource _cts = new();
    private readonly List<Task> _workers = [];
    private Task? _batchWriterTask;
    private ManualResetEventSlim? _pauseGate;

    public long ExtractedCount { get; private set; }
    public event Action? ExtractionProgressed;

    public ContentExtractionWorker(
        FileMetadataRepository fileRepo,
        FileContentRepository contentRepo,
        IndexingJobRepository jobRepo,
        ContentExtractorService extractor,
        IAppLogger logger)
    {
        _fileRepo = fileRepo;
        _contentRepo = contentRepo;
        _jobRepo = jobRepo;
        _extractor = extractor;
        _logger = logger;
    }

    public void Start(ManualResetEventSlim pauseGate)
    {
        _pauseGate = pauseGate;
        _batchWriterTask = Task.Run(BatchWriterLoopAsync);

        int workerCount = Math.Max(1, Math.Min(4, Environment.ProcessorCount / 2));
        for (int i = 0; i < workerCount; i++)
        {
            _workers.Add(Task.Run(WorkerLoopAsync));
        }

        _ = Task.Run(PumpPendingFromDbAsync);
    }

    public void TriggerPendingPump()
    {
        _ = Task.Run(PumpPendingFromDbAsync);
    }

    private async Task PumpPendingFromDbAsync()
    {
        try
        {
            var ids = await _contentRepo.GetPendingExtractionIdsAsync(5000, _cts.Token);
            foreach (var id in ids)
            {
                if (_cts.IsCancellationRequested) break;
                if (_inFlight.TryAdd(id, 0))
                {
                    await _queue.Writer.WriteAsync(id, _cts.Token);
                }
            }
        }
        catch (OperationCanceledException) { /* shutdown */ }
        catch (Exception ex)
        {
            _logger.Warn("Extraction", $"Failed to pump pending extractions: {ex.Message}");
        }
    }

    private async Task WorkerLoopAsync()
    {
        await foreach (var fileId in _queue.Reader.ReadAllAsync(_cts.Token))
        {
            try
            {
                _pauseGate?.Wait(_cts.Token);
                var file = await _fileRepo.GetByIdAsync(fileId, _cts.Token);
                if (file is null || file.IsDirectory || file.IsStale) continue;
                if (file.ContentStatus is not ("queued" or "extracting" or "not_indexed")) continue;

                ExtractionResult result = await ExtractWithLockRetryAsync(file.DisplayPath, file.Extension, _cts.Token);
                await _writeQueue.Writer.WriteAsync(
                    new ExtractedContentBatchItem(fileId, result.Text, result.ToContentStatus(), result.ErrorCode),
                    _cts.Token);

                if (result.Outcome is ExtractionOutcome.Success or ExtractionOutcome.Empty)
                {
                    ExtractedCount++;
                }
                else if (result.Outcome is ExtractionOutcome.Failed or ExtractionOutcome.Timeout)
                {
                    await _jobRepo.LogEventAsync(file.LocationId, "warning", result.ErrorCode ?? "EXTRACTION_FAILED", $"Extraction failed for {file.FileName}: {result.ErrorMessage}", fileId, _cts.Token);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.Warn("Extraction", $"Worker error on file #{fileId}: {ex.Message}");
            }
            finally
            {
                _inFlight.TryRemove(fileId, out _);
            }
        }
    }

    private async Task BatchWriterLoopAsync()
    {
        var batch = new List<ExtractedContentBatchItem>(WriteBatchSize);
        try
        {
            while (await _writeQueue.Reader.WaitToReadAsync(_cts.Token))
            {
                while (batch.Count < WriteBatchSize && _writeQueue.Reader.TryRead(out var item))
                {
                    batch.Add(item);
                }

                if (batch.Count > 0)
                {
                    await _contentRepo.UpsertContentBatchAsync(batch, _cts.Token);
                    batch.Clear();
                    ExtractionProgressed?.Invoke();
                }

                await Task.Delay(30, _cts.Token);
            }
        }
        catch (OperationCanceledException) { /* shutdown */ }
        finally
        {
            if (batch.Count > 0)
            {
                try { await _contentRepo.UpsertContentBatchAsync(batch, CancellationToken.None); } catch { /* ignore */ }
            }
        }
    }

    private async Task<ExtractionResult> ExtractWithLockRetryAsync(string path, string ext, CancellationToken ct)
    {
        int[] delaysMs = [250, 1000];
        var result = await _extractor.ExtractAsync(path, ext, ct);
        for (int attempt = 0; attempt < delaysMs.Length && result.Outcome == ExtractionOutcome.Locked; attempt++)
        {
            await Task.Delay(delaysMs[attempt], ct);
            result = await _extractor.ExtractAsync(path, ext, ct);
        }
        return result;
    }

    public void Dispose()
    {
        _cts.Cancel();
        _queue.Writer.TryComplete();
        _writeQueue.Writer.TryComplete();
        try { Task.WaitAll(_workers.ToArray(), 2000); } catch { /* ignore */ }
        try { _batchWriterTask?.Wait(1000); } catch { /* ignore */ }
        _cts.Dispose();
    }
}
