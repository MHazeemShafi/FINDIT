using FindIt.Storage.Models;
using Microsoft.Data.Sqlite;

namespace FindIt.Storage.Repositories;

public sealed class FileMetadataRepository
{
    private readonly SqliteConnectionFactory _factory;
    private readonly SemaphoreSlim _writerLock;

    public FileMetadataRepository(SqliteConnectionFactory factory, SemaphoreSlim writerLock)
    {
        _factory = factory;
        _writerLock = writerLock;
    }

    public async Task UpsertBatchAsync(IReadOnlyList<FileMetadataRecord> batch, CancellationToken ct = default)
    {
        if (batch.Count == 0) return;

        await _writerLock.WaitAsync(ct);
        try
        {
            using var conn = _factory.CreateConnection();
            using var tx = conn.BeginTransaction();
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO files (
                    canonical_path, display_path, parent_path, file_name, extension,
                    category, is_directory, size_bytes, created_utc, modified_utc,
                    last_indexed_utc, attributes, location_id, content_status, content_error_code, is_stale
                )
                VALUES (
                    $cpath, $dpath, $parent, $name, $ext,
                    $cat, $isdir, $size, $created, $modified,
                    $indexed, $attrs, $locId, $status, $err, 0
                )
                ON CONFLICT(canonical_path) DO UPDATE SET
                    display_path = excluded.display_path,
                    parent_path = excluded.parent_path,
                    file_name = excluded.file_name,
                    extension = excluded.extension,
                    category = excluded.category,
                    is_directory = excluded.is_directory,
                    size_bytes = excluded.size_bytes,
                    modified_utc = excluded.modified_utc,
                    last_indexed_utc = excluded.last_indexed_utc,
                    attributes = excluded.attributes,
                    location_id = excluded.location_id,
                    content_status = CASE
                        WHEN files.size_bytes != excluded.size_bytes OR files.modified_utc != excluded.modified_utc
                        THEN excluded.content_status
                        ELSE files.content_status
                    END,
                    is_stale = 0;
                """;

            var pCpath = cmd.Parameters.Add("$cpath", SqliteType.Text);
            var pDpath = cmd.Parameters.Add("$dpath", SqliteType.Text);
            var pParent = cmd.Parameters.Add("$parent", SqliteType.Text);
            var pName = cmd.Parameters.Add("$name", SqliteType.Text);
            var pExt = cmd.Parameters.Add("$ext", SqliteType.Text);
            var pCat = cmd.Parameters.Add("$cat", SqliteType.Text);
            var pIsDir = cmd.Parameters.Add("$isdir", SqliteType.Integer);
            var pSize = cmd.Parameters.Add("$size", SqliteType.Integer);
            var pCreated = cmd.Parameters.Add("$created", SqliteType.Integer);
            var pModified = cmd.Parameters.Add("$modified", SqliteType.Integer);
            var pIndexed = cmd.Parameters.Add("$indexed", SqliteType.Integer);
            var pAttrs = cmd.Parameters.Add("$attrs", SqliteType.Integer);
            var pLocId = cmd.Parameters.Add("$locId", SqliteType.Integer);
            var pStatus = cmd.Parameters.Add("$status", SqliteType.Text);
            var pErr = cmd.Parameters.Add("$err", SqliteType.Text);

            foreach (var item in batch)
            {
                pCpath.Value = item.CanonicalPath;
                pDpath.Value = item.DisplayPath;
                pParent.Value = item.ParentPath;
                pName.Value = item.FileName;
                pExt.Value = item.Extension;
                pCat.Value = item.Category;
                pIsDir.Value = item.IsDirectory ? 1 : 0;
                pSize.Value = item.SizeBytes;
                pCreated.Value = (object?)item.CreatedUtc ?? DBNull.Value;
                pModified.Value = item.ModifiedUtc;
                pIndexed.Value = item.LastIndexedUtc;
                pAttrs.Value = item.Attributes;
                pLocId.Value = (object?)item.LocationId ?? DBNull.Value;
                pStatus.Value = item.ContentStatus;
                pErr.Value = (object?)item.ContentErrorCode ?? DBNull.Value;
                await cmd.ExecuteNonQueryAsync(ct);
            }

            tx.Commit();
        }
        finally
        {
            _writerLock.Release();
        }
    }

    public async Task<FilesQueryResult> QueryFilesAsync(FilesQuery query, CancellationToken ct = default)
    {
        using var conn = _factory.CreateConnection();

        var whereClauses = new List<string> { "is_stale = 0" };
        if (query.LocationId.HasValue) whereClauses.Add("location_id = $locId");
        if (!string.IsNullOrWhiteSpace(query.Category) && query.Category != "all")
        {
            whereClauses.Add("category = $cat");
        }
        string whereSql = string.Join(" AND ", whereClauses);

        string orderCol = query.SortBy?.ToLowerInvariant() switch
        {
            "name" => "file_name COLLATE NOCASE",
            "type" => "extension",
            "location" => "parent_path COLLATE NOCASE",
            "size" => "size_bytes",
            "status" => "content_status",
            _ => "modified_utc"
        };
        string orderDir = string.Equals(query.SortDir, "asc", StringComparison.OrdinalIgnoreCase) ? "ASC" : "DESC";

        long totalCount;
        using (var countCmd = conn.CreateCommand())
        {
            countCmd.CommandText = $"SELECT COUNT(*) FROM files WHERE {whereSql};";
            if (query.LocationId.HasValue) countCmd.Parameters.AddWithValue("$locId", query.LocationId.Value);
            if (!string.IsNullOrWhiteSpace(query.Category) && query.Category != "all")
            {
                countCmd.Parameters.AddWithValue("$cat", query.Category);
            }
            totalCount = Convert.ToInt64(await countCmd.ExecuteScalarAsync(ct));
        }

        var items = new List<FileMetadataRecord>();
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = $"""
                SELECT id, canonical_path, display_path, parent_path, file_name, extension,
                       category, is_directory, size_bytes, created_utc, modified_utc,
                       last_indexed_utc, attributes, location_id, content_status, content_error_code, is_stale
                FROM files
                WHERE {whereSql}
                ORDER BY {orderCol} {orderDir}, id ASC
                LIMIT $limit OFFSET $offset;
                """;
            if (query.LocationId.HasValue) cmd.Parameters.AddWithValue("$locId", query.LocationId.Value);
            if (!string.IsNullOrWhiteSpace(query.Category) && query.Category != "all")
            {
                cmd.Parameters.AddWithValue("$cat", query.Category);
            }
            cmd.Parameters.AddWithValue("$limit", Math.Clamp(query.Limit, 1, 500));
            cmd.Parameters.AddWithValue("$offset", Math.Max(0, query.Offset));

            using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                items.Add(ReadFile(reader));
            }
        }

        return new FilesQueryResult(items, totalCount);
    }

    public async Task<FileMetadataRecord?> GetByIdAsync(long fileId, CancellationToken ct = default)
    {
        using var conn = _factory.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, canonical_path, display_path, parent_path, file_name, extension,
                   category, is_directory, size_bytes, created_utc, modified_utc,
                   last_indexed_utc, attributes, location_id, content_status, content_error_code, is_stale
            FROM files WHERE id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", fileId);
        using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? ReadFile(reader) : null;
    }

    public async Task DeleteByPathOrPrefixAsync(string canonicalPath, CancellationToken ct = default)
    {
        await _writerLock.WaitAsync(ct);
        try
        {
            using var conn = _factory.CreateConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                DELETE FROM files
                WHERE canonical_path = $exact
                   OR canonical_path LIKE $prefix;
                """;
            cmd.Parameters.AddWithValue("$exact", canonicalPath);
            cmd.Parameters.AddWithValue("$prefix", canonicalPath.TrimEnd('\\') + "\\%");
            await cmd.ExecuteNonQueryAsync(ct);
        }
        finally
        {
            _writerLock.Release();
        }
    }

    public async Task RenameAsync(
        string oldCanonicalPath,
        string newCanonicalPath,
        string newDisplayPath,
        string newParentPath,
        string newFileName,
        string newExtension,
        string newCategory,
        CancellationToken ct = default)
    {
        await _writerLock.WaitAsync(ct);
        try
        {
            using var conn = _factory.CreateConnection();
            using var tx = conn.BeginTransaction();

            // Remove any conflicting target first
            using (var del = conn.CreateCommand())
            {
                del.Transaction = tx;
                del.CommandText = "DELETE FROM files WHERE canonical_path = $newPath;";
                del.Parameters.AddWithValue("$newPath", newCanonicalPath);
                await del.ExecuteNonQueryAsync(ct);
            }

            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = """
                    UPDATE files
                    SET canonical_path = $newPath,
                        display_path = $displayPath,
                        parent_path = $parent,
                        file_name = $name,
                        extension = $ext,
                        category = $cat,
                        last_indexed_utc = $now
                    WHERE canonical_path = $oldPath;
                    """;
                cmd.Parameters.AddWithValue("$newPath", newCanonicalPath);
                cmd.Parameters.AddWithValue("$displayPath", newDisplayPath);
                cmd.Parameters.AddWithValue("$parent", newParentPath);
                cmd.Parameters.AddWithValue("$name", newFileName);
                cmd.Parameters.AddWithValue("$ext", newExtension);
                cmd.Parameters.AddWithValue("$cat", newCategory);
                cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                cmd.Parameters.AddWithValue("$oldPath", oldCanonicalPath);
                await cmd.ExecuteNonQueryAsync(ct);
            }

            tx.Commit();
        }
        finally
        {
            _writerLock.Release();
        }
    }

    public async Task<int> MarkAndPurgeMissingAsync(long locationId, long scanStartedUtcMs, CancellationToken ct = default)
    {
        await _writerLock.WaitAsync(ct);
        try
        {
            using var conn = _factory.CreateConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                DELETE FROM files
                WHERE location_id = $locId
                  AND last_indexed_utc < $scanStarted;
                """;
            cmd.Parameters.AddWithValue("$locId", locationId);
            cmd.Parameters.AddWithValue("$scanStarted", scanStartedUtcMs);
            return await cmd.ExecuteNonQueryAsync(ct);
        }
        finally
        {
            _writerLock.Release();
        }
    }

    public async Task ClearLocationFilesAsync(long locationId, CancellationToken ct = default)
    {
        await _writerLock.WaitAsync(ct);
        try
        {
            using var conn = _factory.CreateConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM files WHERE location_id = $locId;";
            cmd.Parameters.AddWithValue("$locId", locationId);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        finally
        {
            _writerLock.Release();
        }
    }

    private static FileMetadataRecord ReadFile(SqliteDataReader r) => new(
        Id: r.GetInt64(0),
        CanonicalPath: r.GetString(1),
        DisplayPath: r.GetString(2),
        ParentPath: r.GetString(3),
        FileName: r.GetString(4),
        Extension: r.GetString(5),
        Category: r.GetString(6),
        IsDirectory: r.GetInt32(7) != 0,
        SizeBytes: r.GetInt64(8),
        CreatedUtc: r.IsDBNull(9) ? null : r.GetInt64(9),
        ModifiedUtc: r.GetInt64(10),
        LastIndexedUtc: r.GetInt64(11),
        Attributes: r.GetInt32(12),
        LocationId: r.IsDBNull(13) ? null : r.GetInt64(13),
        ContentStatus: r.GetString(14),
        ContentErrorCode: r.IsDBNull(15) ? null : r.GetString(15),
        IsStale: r.GetInt32(16) != 0
    );
}
