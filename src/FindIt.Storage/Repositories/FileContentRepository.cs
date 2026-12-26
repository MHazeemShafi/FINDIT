using Microsoft.Data.Sqlite;

namespace FindIt.Storage.Repositories;

public sealed record ExtractedContentBatchItem(
    long FileId,
    string ExtractedText,
    string ContentStatus,
    string? ErrorCode
);

public sealed record FileContentRecord(long FileId, string ExtractedText, int CharCount, long ExtractedUtc);

public sealed class FileContentRepository
{
    private readonly SqliteConnectionFactory _factory;
    private readonly SemaphoreSlim _writerLock;

    public FileContentRepository(SqliteConnectionFactory factory, SemaphoreSlim writerLock)
    {
        _factory = factory;
        _writerLock = writerLock;
    }

    public async Task UpsertContentBatchAsync(
        IReadOnlyList<ExtractedContentBatchItem> items,
        CancellationToken ct = default)
    {
        if (items.Count == 0) return;

        await _writerLock.WaitAsync(ct);
        try
        {
            using var conn = _factory.CreateConnection();
            using var tx = conn.BeginTransaction();

            using var upsertCmd = conn.CreateCommand();
            upsertCmd.Transaction = tx;
            upsertCmd.CommandText = """
                INSERT INTO file_contents (file_id, extracted_text, char_count, extracted_utc)
                VALUES ($id, $text, $chars, $now)
                ON CONFLICT(file_id) DO UPDATE SET
                    extracted_text = excluded.extracted_text,
                    char_count = excluded.char_count,
                    extracted_utc = excluded.extracted_utc;
                """;
            var pUpId = upsertCmd.Parameters.Add("$id", SqliteType.Integer);
            var pUpText = upsertCmd.Parameters.Add("$text", SqliteType.Text);
            var pUpChars = upsertCmd.Parameters.Add("$chars", SqliteType.Integer);
            var pUpNow = upsertCmd.Parameters.Add("$now", SqliteType.Integer);

            using var delCmd = conn.CreateCommand();
            delCmd.Transaction = tx;
            delCmd.CommandText = "DELETE FROM file_contents WHERE file_id = $id;";
            var pDelId = delCmd.Parameters.Add("$id", SqliteType.Integer);

            using var statusCmd = conn.CreateCommand();
            statusCmd.Transaction = tx;
            statusCmd.CommandText = """
                UPDATE files
                SET content_status = $status,
                    content_error_code = $err
                WHERE id = $id;
                """;
            var pStId = statusCmd.Parameters.Add("$id", SqliteType.Integer);
            var pStStatus = statusCmd.Parameters.Add("$status", SqliteType.Text);
            var pStErr = statusCmd.Parameters.Add("$err", SqliteType.Text);

            long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            foreach (var item in items)
            {
                if (!string.IsNullOrEmpty(item.ExtractedText))
                {
                    pUpId.Value = item.FileId;
                    pUpText.Value = item.ExtractedText;
                    pUpChars.Value = item.ExtractedText.Length;
                    pUpNow.Value = nowMs;
                    await upsertCmd.ExecuteNonQueryAsync(ct);
                }
                else
                {
                    pDelId.Value = item.FileId;
                    await delCmd.ExecuteNonQueryAsync(ct);
                }

                pStId.Value = item.FileId;
                pStStatus.Value = item.ContentStatus;
                pStErr.Value = (object?)item.ErrorCode ?? DBNull.Value;
                await statusCmd.ExecuteNonQueryAsync(ct);
            }

            tx.Commit();
        }
        finally
        {
            _writerLock.Release();
        }
    }

    public async Task<int> RequeueFailedExtractionsAsync(CancellationToken ct = default)
    {
        await _writerLock.WaitAsync(ct);
        try
        {
            using var conn = _factory.CreateConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                UPDATE files
                SET content_status = 'queued',
                    content_error_code = NULL
                WHERE content_status = 'failed' AND is_stale = 0;
                """;
            return await cmd.ExecuteNonQueryAsync(ct);
        }
        finally
        {
            _writerLock.Release();
        }
    }

    public async Task UpsertContentAsync(
        long fileId,
        string extractedText,
        string contentStatus,
        string? errorCode = null,
        CancellationToken ct = default)
    {
        await _writerLock.WaitAsync(ct);
        try
        {
            using var conn = _factory.CreateConnection();
            using var tx = conn.BeginTransaction();

            if (!string.IsNullOrEmpty(extractedText))
            {
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = """
                    INSERT INTO file_contents (file_id, extracted_text, char_count, extracted_utc)
                    VALUES ($id, $text, $chars, $now)
                    ON CONFLICT(file_id) DO UPDATE SET
                        extracted_text = excluded.extracted_text,
                        char_count = excluded.char_count,
                        extracted_utc = excluded.extracted_utc;
                    """;
                cmd.Parameters.AddWithValue("$id", fileId);
                cmd.Parameters.AddWithValue("$text", extractedText);
                cmd.Parameters.AddWithValue("$chars", extractedText.Length);
                cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                await cmd.ExecuteNonQueryAsync(ct);
            }
            else
            {
                using var del = conn.CreateCommand();
                del.Transaction = tx;
                del.CommandText = "DELETE FROM file_contents WHERE file_id = $id;";
                del.Parameters.AddWithValue("$id", fileId);
                await del.ExecuteNonQueryAsync(ct);
            }

            using (var upd = conn.CreateCommand())
            {
                upd.Transaction = tx;
                upd.CommandText = """
                    UPDATE files
                    SET content_status = $status,
                        content_error_code = $err
                    WHERE id = $id;
                    """;
                upd.Parameters.AddWithValue("$id", fileId);
                upd.Parameters.AddWithValue("$status", contentStatus);
                upd.Parameters.AddWithValue("$err", (object?)errorCode ?? DBNull.Value);
                await upd.ExecuteNonQueryAsync(ct);
            }

            tx.Commit();
        }
        finally
        {
            _writerLock.Release();
        }
    }

    public async Task MarkContentStatusAsync(
        long fileId,
        string contentStatus,
        string? errorCode = null,
        CancellationToken ct = default)
    {
        await _writerLock.WaitAsync(ct);
        try
        {
            using var conn = _factory.CreateConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                UPDATE files
                SET content_status = $status,
                    content_error_code = $err
                WHERE id = $id;
                """;
            cmd.Parameters.AddWithValue("$id", fileId);
            cmd.Parameters.AddWithValue("$status", contentStatus);
            cmd.Parameters.AddWithValue("$err", (object?)errorCode ?? DBNull.Value);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        finally
        {
            _writerLock.Release();
        }
    }

    public async Task<FileContentRecord?> GetByFileIdAsync(long fileId, CancellationToken ct = default)
    {
        using var conn = _factory.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT file_id, extracted_text, char_count, extracted_utc
            FROM file_contents
            WHERE file_id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", fileId);
        using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;
        return new FileContentRecord(
            reader.GetInt64(0),
            reader.GetString(1),
            reader.GetInt32(2),
            reader.GetInt64(3));
    }

    public async Task<IReadOnlyList<long>> GetPendingExtractionIdsAsync(int limit = 2000, CancellationToken ct = default)
    {
        using var conn = _factory.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id FROM files
            WHERE is_directory = 0
              AND is_stale = 0
              AND content_status IN ('queued', 'extracting', 'not_indexed')
            LIMIT $limit;
            """;
        cmd.Parameters.AddWithValue("$limit", limit);
        var ids = new List<long>();
        using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct)) ids.Add(reader.GetInt64(0));
        return ids;
    }
}
