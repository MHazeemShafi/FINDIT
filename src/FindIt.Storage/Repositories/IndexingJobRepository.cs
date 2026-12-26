using FindIt.Storage.Models;
using Microsoft.Data.Sqlite;

namespace FindIt.Storage.Repositories;

public sealed class IndexingJobRepository
{
    private readonly SqliteConnectionFactory _factory;
    private readonly SemaphoreSlim _writerLock;

    public IndexingJobRepository(SqliteConnectionFactory factory, SemaphoreSlim writerLock)
    {
        _factory = factory;
        _writerLock = writerLock;
    }

    public async Task<long> CreateJobAsync(long? locationId, string jobType, CancellationToken ct = default)
    {
        await _writerLock.WaitAsync(ct);
        try
        {
            using var conn = _factory.CreateConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO indexing_jobs (location_id, job_type, state, started_at)
                VALUES ($locId, $type, 'running', $now);
                SELECT last_insert_rowid();
                """;
            cmd.Parameters.AddWithValue("$locId", (object?)locationId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$type", jobType);
            cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
            return Convert.ToInt64(await cmd.ExecuteScalarAsync(ct));
        }
        finally
        {
            _writerLock.Release();
        }
    }

    public async Task UpdateJobProgressAsync(
        long jobId,
        string state,
        long discovered,
        long processed,
        long skipped,
        long errors,
        bool finished = false,
        CancellationToken ct = default)
    {
        await _writerLock.WaitAsync(ct);
        try
        {
            using var conn = _factory.CreateConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                UPDATE indexing_jobs
                SET state = $state,
                    discovered_count = $disc,
                    processed_count = $proc,
                    skipped_count = $skip,
                    error_count = $err,
                    finished_at = CASE WHEN $done = 1 THEN $now ELSE finished_at END
                WHERE id = $id;
                """;
            cmd.Parameters.AddWithValue("$id", jobId);
            cmd.Parameters.AddWithValue("$state", state);
            cmd.Parameters.AddWithValue("$disc", discovered);
            cmd.Parameters.AddWithValue("$proc", processed);
            cmd.Parameters.AddWithValue("$skip", skipped);
            cmd.Parameters.AddWithValue("$err", errors);
            cmd.Parameters.AddWithValue("$done", finished ? 1 : 0);
            cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
            await cmd.ExecuteNonQueryAsync(ct);
        }
        finally
        {
            _writerLock.Release();
        }
    }

    public async Task LogEventAsync(
        long? locationId,
        string severity,
        string code,
        string message,
        long? fileId = null,
        CancellationToken ct = default)
    {
        await _writerLock.WaitAsync(ct);
        try
        {
            using var conn = _factory.CreateConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO indexing_events (location_id, file_id, severity, code, message, created_at)
                VALUES ($locId, $fileId, $sev, $code, $msg, $now);
                """;
            cmd.Parameters.AddWithValue("$locId", (object?)locationId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$fileId", (object?)fileId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$sev", severity);
            cmd.Parameters.AddWithValue("$code", code);
            cmd.Parameters.AddWithValue("$msg", message);
            cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
            await cmd.ExecuteNonQueryAsync(ct);
        }
        finally
        {
            _writerLock.Release();
        }
    }

    public async Task<IReadOnlyList<IndexingEventRecord>> GetRecentEventsAsync(int limit = 50, CancellationToken ct = default)
    {
        using var conn = _factory.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, location_id, file_id, severity, code, message, created_at
            FROM indexing_events
            ORDER BY id DESC
            LIMIT $limit;
            """;
        cmd.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 200));

        var list = new List<IndexingEventRecord>();
        using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            list.Add(new IndexingEventRecord(
                Id: reader.GetInt64(0),
                LocationId: reader.IsDBNull(1) ? null : reader.GetInt64(1),
                FileId: reader.IsDBNull(2) ? null : reader.GetInt64(2),
                Severity: reader.GetString(3),
                Code: reader.GetString(4),
                Message: reader.GetString(5),
                CreatedAt: reader.GetString(6)
            ));
        }
        return list;
    }

    public async Task<IReadOnlyList<long>> RecoverInterruptedJobsAsync(CancellationToken ct = default)
    {
        await _writerLock.WaitAsync(ct);
        try
        {
            using var conn = _factory.CreateConnection();
            var interruptedLocations = new List<long>();
            using (var sel = conn.CreateCommand())
            {
                sel.CommandText = "SELECT DISTINCT location_id FROM indexing_jobs WHERE state IN ('running', 'paused') AND location_id IS NOT NULL;";
                using var reader = await sel.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct)) interruptedLocations.Add(reader.GetInt64(0));
            }

            using (var upd = conn.CreateCommand())
            {
                upd.CommandText = """
                    UPDATE indexing_jobs
                    SET state = 'interrupted', finished_at = $now
                    WHERE state IN ('running', 'paused');
                    """;
                upd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
                await upd.ExecuteNonQueryAsync(ct);
            }

            return interruptedLocations;
        }
        finally
        {
            _writerLock.Release();
        }
    }

    public async Task<HomeStatsSnapshot> GetHomeStatsAsync(string currentState, CancellationToken ct = default)
    {
        using var conn = _factory.CreateConnection();

        long totalFiles, contentIndexed, pendingExtraction, failedExtraction;
        using (var c1 = conn.CreateCommand())
        {
            c1.CommandText = """
                SELECT
                    COUNT(*),
                    COALESCE(SUM(CASE WHEN content_status = 'indexed_content' THEN 1 ELSE 0 END), 0),
                    COALESCE(SUM(CASE WHEN content_status IN ('queued', 'extracting', 'not_indexed') THEN 1 ELSE 0 END), 0),
                    COALESCE(SUM(CASE WHEN content_status = 'failed' THEN 1 ELSE 0 END), 0)
                FROM files
                WHERE is_stale = 0;
                """;
            using var r = await c1.ExecuteReaderAsync(ct);
            await r.ReadAsync(ct);
            totalFiles = r.GetInt64(0);
            contentIndexed = r.GetInt64(1);
            pendingExtraction = r.GetInt64(2);
            failedExtraction = r.GetInt64(3);
        }

        int locCount;
        using (var c2 = conn.CreateCommand())
        {
            c2.CommandText = "SELECT COUNT(*) FROM indexed_locations;";
            locCount = Convert.ToInt32(await c2.ExecuteScalarAsync(ct));
        }

        string? lastScan;
        using (var c3 = conn.CreateCommand())
        {
            c3.CommandText = "SELECT MAX(last_scan_completed_at) FROM indexed_locations;";
            lastScan = await c3.ExecuteScalarAsync(ct) as string;
        }

        var events = await GetRecentEventsAsync(8, ct);
        return new HomeStatsSnapshot(
            totalFiles,
            locCount,
            contentIndexed,
            pendingExtraction,
            failedExtraction,
            currentState,
            lastScan,
            events);
    }

    public async Task<IReadOnlyList<IndexingJobRecord>> ListJobsAsync(int limit = 25, CancellationToken ct = default)
    {
        using var conn = _factory.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, location_id, job_type, state, discovered_count, processed_count, skipped_count, error_count, started_at, finished_at
            FROM indexing_jobs
            ORDER BY id DESC
            LIMIT $limit;
            """;
        cmd.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 100));
        var list = new List<IndexingJobRecord>();
        using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            list.Add(new IndexingJobRecord(
                reader.GetInt64(0),
                reader.IsDBNull(1) ? null : reader.GetInt64(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetInt64(4),
                reader.GetInt64(5),
                reader.GetInt64(6),
                reader.GetInt64(7),
                reader.GetString(8),
                reader.IsDBNull(9) ? null : reader.GetString(9)));
        }
        return list;
    }

    public async Task ClearCompletedJobsAsync(CancellationToken ct = default)
    {
        await _writerLock.WaitAsync(ct);
        try
        {
            using var conn = _factory.CreateConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM indexing_jobs WHERE state IN ('completed', 'cancelled', 'interrupted', 'failed');";
            await cmd.ExecuteNonQueryAsync(ct);
        }
        finally
        {
            _writerLock.Release();
        }
    }
}
