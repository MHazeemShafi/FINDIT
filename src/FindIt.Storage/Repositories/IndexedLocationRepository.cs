using FindIt.Storage.Models;
using Microsoft.Data.Sqlite;

namespace FindIt.Storage.Repositories;

public sealed class IndexedLocationRepository
{
    private readonly SqliteConnectionFactory _factory;
    private readonly SemaphoreSlim _writerLock;
    private readonly DatabaseMigrator _migrator;

    public IndexedLocationRepository(
        SqliteConnectionFactory factory,
        SemaphoreSlim writerLock,
        DatabaseMigrator migrator)
    {
        _factory = factory;
        _writerLock = writerLock;
        _migrator = migrator;
    }

    public async Task<IReadOnlyList<IndexedLocationRecord>> ListAsync(CancellationToken ct = default)
    {
        using var conn = _factory.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT l.id, l.root_path, l.display_name, l.is_full_drive, l.status,
                   l.last_scan_started_at, l.last_scan_completed_at, l.last_error, l.created_at,
                   (SELECT COUNT(*) FROM files f WHERE f.location_id = l.id AND f.is_stale = 0) AS file_count
            FROM indexed_locations l
            ORDER BY l.created_at ASC;
            """;

        var list = new List<IndexedLocationRecord>();
        using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            list.Add(ReadLocation(reader));
        }
        return list;
    }

    public async Task<IndexedLocationRecord?> GetByIdAsync(long id, CancellationToken ct = default)
    {
        using var conn = _factory.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT l.id, l.root_path, l.display_name, l.is_full_drive, l.status,
                   l.last_scan_started_at, l.last_scan_completed_at, l.last_error, l.created_at,
                   (SELECT COUNT(*) FROM files f WHERE f.location_id = l.id AND f.is_stale = 0) AS file_count
            FROM indexed_locations l
            WHERE l.id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", id);
        using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? ReadLocation(reader) : null;
    }

    public async Task<IndexedLocationRecord> AddAsync(
        string canonicalRoot,
        string displayName,
        bool isFullDrive,
        IEnumerable<string>? exclusions = null,
        CancellationToken ct = default)
    {
        await _writerLock.WaitAsync(ct);
        try
        {
            using var conn = _factory.CreateConnection();
            using var tx = conn.BeginTransaction();

            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = """
                    INSERT INTO indexed_locations (root_path, display_name, is_full_drive, status, created_at)
                    VALUES ($root, $name, $full, 'active', $now)
                    ON CONFLICT(root_path) DO UPDATE SET
                        display_name = excluded.display_name,
                        status = 'active',
                        last_error = NULL;
                    """;
                cmd.Parameters.AddWithValue("$root", canonicalRoot);
                cmd.Parameters.AddWithValue("$name", displayName);
                cmd.Parameters.AddWithValue("$full", isFullDrive ? 1 : 0);
                cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
                await cmd.ExecuteNonQueryAsync(ct);
            }

            long locationId;
            using (var idCmd = conn.CreateCommand())
            {
                idCmd.Transaction = tx;
                idCmd.CommandText = "SELECT id FROM indexed_locations WHERE root_path = $root;";
                idCmd.Parameters.AddWithValue("$root", canonicalRoot);
                locationId = Convert.ToInt64(await idCmd.ExecuteScalarAsync(ct));
            }

            if (exclusions is not null)
            {
                foreach (var pattern in exclusions.Where(p => !string.IsNullOrWhiteSpace(p)))
                {
                    using var exCmd = conn.CreateCommand();
                    exCmd.Transaction = tx;
                    exCmd.CommandText = """
                        INSERT INTO location_exclusions (location_id, pattern, kind)
                        VALUES ($locId, $pattern, 'folder');
                        """;
                    exCmd.Parameters.AddWithValue("$locId", locationId);
                    exCmd.Parameters.AddWithValue("$pattern", pattern.Trim());
                    await exCmd.ExecuteNonQueryAsync(ct);
                }
            }

            tx.Commit();
            await BackupLocationsInternalAsync(conn, ct);
            return (await GetByIdAsync(locationId, ct))!;
        }
        finally
        {
            _writerLock.Release();
        }
    }

    public async Task RemoveAsync(long locationId, CancellationToken ct = default)
    {
        await _writerLock.WaitAsync(ct);
        try
        {
            using var conn = _factory.CreateConnection();
            using var tx = conn.BeginTransaction();

            // Fetch remaining active roots to preserve files covered by overlapping roots
            var remainingRoots = new List<(long Id, string RootPath)>();
            using (var rCmd = conn.CreateCommand())
            {
                rCmd.Transaction = tx;
                rCmd.CommandText = "SELECT id, root_path FROM indexed_locations WHERE id != $id;";
                rCmd.Parameters.AddWithValue("$id", locationId);
                using var reader = await rCmd.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct))
                {
                    remainingRoots.Add((reader.GetInt64(0), reader.GetString(1)));
                }
            }

            // Reassign overlapping files to another matching root before deleting orphaned ones
            foreach (var (otherId, otherRoot) in remainingRoots)
            {
                using var reassign = conn.CreateCommand();
                reassign.Transaction = tx;
                reassign.CommandText = """
                    UPDATE files
                    SET location_id = $otherId
                    WHERE location_id = $oldId
                      AND (canonical_path = $rootExact OR canonical_path LIKE $rootPrefix);
                    """;
                reassign.Parameters.AddWithValue("$otherId", otherId);
                reassign.Parameters.AddWithValue("$oldId", locationId);
                reassign.Parameters.AddWithValue("$rootExact", otherRoot);
                reassign.Parameters.AddWithValue("$rootPrefix", otherRoot.TrimEnd('\\') + "\\%");
                await reassign.ExecuteNonQueryAsync(ct);
            }

            using (var delFiles = conn.CreateCommand())
            {
                delFiles.Transaction = tx;
                delFiles.CommandText = "DELETE FROM files WHERE location_id = $id;";
                delFiles.Parameters.AddWithValue("$id", locationId);
                await delFiles.ExecuteNonQueryAsync(ct);
            }

            using (var delLoc = conn.CreateCommand())
            {
                delLoc.Transaction = tx;
                delLoc.CommandText = "DELETE FROM indexed_locations WHERE id = $id;";
                delLoc.Parameters.AddWithValue("$id", locationId);
                await delLoc.ExecuteNonQueryAsync(ct);
            }

            tx.Commit();
            await BackupLocationsInternalAsync(conn, ct);
        }
        finally
        {
            _writerLock.Release();
        }
    }

    public async Task UpdateStatusAsync(
        long locationId,
        string status,
        string? scanStartedAt = null,
        string? scanCompletedAt = null,
        string? lastError = null,
        CancellationToken ct = default)
    {
        await _writerLock.WaitAsync(ct);
        try
        {
            using var conn = _factory.CreateConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                UPDATE indexed_locations
                SET status = $status,
                    last_scan_started_at = COALESCE($started, last_scan_started_at),
                    last_scan_completed_at = COALESCE($completed, last_scan_completed_at),
                    last_error = $err
                WHERE id = $id;
                """;
            cmd.Parameters.AddWithValue("$id", locationId);
            cmd.Parameters.AddWithValue("$status", status);
            cmd.Parameters.AddWithValue("$started", (object?)scanStartedAt ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$completed", (object?)scanCompletedAt ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$err", (object?)lastError ?? DBNull.Value);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        finally
        {
            _writerLock.Release();
        }
    }

    public async Task<IReadOnlyList<string>> GetExclusionsAsync(long locationId, CancellationToken ct = default)
    {
        using var conn = _factory.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT pattern FROM location_exclusions
            WHERE location_id = $id OR location_id IS NULL;
            """;
        cmd.Parameters.AddWithValue("$id", locationId);
        var list = new List<string>();
        using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct)) list.Add(reader.GetString(0));
        return list;
    }

    private async Task BackupLocationsInternalAsync(SqliteConnection conn, CancellationToken ct)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT root_path, display_name, is_full_drive FROM indexed_locations;";
        var items = new List<(string, string, bool)>();
        using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            items.Add((reader.GetString(0), reader.GetString(1), reader.GetInt32(2) != 0));
        }
        _migrator.ExportConfigBackup(items);
    }

    private static IndexedLocationRecord ReadLocation(SqliteDataReader r) => new(
        Id: r.GetInt64(0),
        RootPath: r.GetString(1),
        DisplayName: r.GetString(2),
        IsFullDrive: r.GetInt32(3) != 0,
        Status: r.GetString(4),
        LastScanStartedAt: r.IsDBNull(5) ? null : r.GetString(5),
        LastScanCompletedAt: r.IsDBNull(6) ? null : r.GetString(6),
        LastError: r.IsDBNull(7) ? null : r.GetString(7),
        CreatedAt: r.GetString(8),
        FileCount: r.GetInt64(9)
    );
}
