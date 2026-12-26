using System.IO;
using System.Text.Json;
using FindIt.Core.Contracts;
using FindIt.Core.Logging;
using Microsoft.Data.Sqlite;

namespace FindIt.Storage;

public sealed class DatabaseMigrator
{
    private const int CurrentSchemaVersion = 3;
    private readonly SqliteConnectionFactory _factory;
    private readonly IAppLogger _logger;
    private readonly SemaphoreSlim _writerLock;

    public DatabaseMigrator(SqliteConnectionFactory factory, IAppLogger logger, SemaphoreSlim writerLock)
    {
        _factory = factory;
        _logger = logger;
        _writerLock = writerLock;
    }

    public bool NeedsRecovery { get; private set; }
    public string? RecoveryMessage { get; private set; }

    public void InitializeAndMigrate()
    {
        _writerLock.Wait();
        try
        {
            using var conn = _factory.CreateConnection();
            EnsureSchemaMigrationsTable(conn);

            int version = GetCurrentVersion(conn);
            if (version > 0 && !WasCleanShutdown(conn))
            {
                _logger.Warn("Storage", "Unclean shutdown detected; running PRAGMA quick_check.");
                if (!RunQuickCheck(conn))
                {
                    NeedsRecovery = true;
                    RecoveryMessage = "Index database integrity check failed. Rebuilding from backup.";
                    _logger.Error("Storage", RecoveryMessage);
                    conn.Close();
                    RebuildCorruptDatabase();
                    return;
                }
            }

            if (version < CurrentSchemaVersion)
            {
                if (version > 0 && File.Exists(_factory.DatabasePath))
                {
                    File.Copy(_factory.DatabasePath, _factory.DatabasePath + ".bak", overwrite: true);
                }

                if (version < 1) ApplyMigration001(conn);
                if (version < 2) ApplyMigration002(conn);
                if (version < 3) ApplyMigration003(conn);
            }

            SetCleanShutdownMarker(conn, false);
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 11 || ex.SqliteErrorCode == 26)
        {
            NeedsRecovery = true;
            RecoveryMessage = $"Database corruption detected ({ex.Message}); rebuilt fresh index.";
            _logger.Error("Storage", RecoveryMessage, ex);
            RebuildCorruptDatabase();
        }
        finally
        {
            _writerLock.Release();
        }
    }

    public async Task<(bool Ok, string Message)> VerifyIntegrityAsync()
    {
        await _writerLock.WaitAsync();
        try
        {
            using var conn = _factory.CreateConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "PRAGMA quick_check;";
            var res = (await cmd.ExecuteScalarAsync())?.ToString() ?? "unknown";
            bool ok = string.Equals(res, "ok", StringComparison.OrdinalIgnoreCase);
            return (ok, ok ? "Database integrity check passed (ok)." : $"Integrity check returned: {res}");
        }
        catch (Exception ex)
        {
            return (false, $"Integrity check failed: {ex.Message}");
        }
        finally
        {
            _writerLock.Release();
        }
    }

    public async Task ResetIndexAsync(bool clearLocationsAndHistory)
    {
        await _writerLock.WaitAsync();
        try
        {
            using var conn = _factory.CreateConnection();
            using var tx = conn.BeginTransaction();
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = clearLocationsAndHistory
                ? """
                  DELETE FROM favorites;
                  DELETE FROM recent_searches;
                  DELETE FROM file_contents;
                  DELETE FROM files;
                  DELETE FROM indexing_events;
                  DELETE FROM indexing_jobs;
                  DELETE FROM location_exclusions;
                  DELETE FROM indexed_locations;
                  """
                : """
                  DELETE FROM file_contents;
                  DELETE FROM files;
                  DELETE FROM indexing_events;
                  DELETE FROM indexing_jobs;
                  """;
            await cmd.ExecuteNonQueryAsync();
            tx.Commit();
        }
        finally
        {
            _writerLock.Release();
        }
    }

    public void MarkCleanShutdown()
    {
        if (!_writerLock.Wait(2000)) return;
        try
        {
            using var conn = _factory.CreateConnection();
            SetCleanShutdownMarker(conn, true);
        }
        catch (Exception ex)
        {
            _logger.Warn("Storage", $"Could not mark clean shutdown: {ex.Message}");
        }
        finally
        {
            _writerLock.Release();
        }
    }

    public void ExportConfigBackup(IEnumerable<(string RootPath, string DisplayName, bool IsFullDrive)> locations)
    {
        try
        {
            var backupPath = Path.Combine(Path.GetDirectoryName(_factory.DatabasePath)!, "config-backup.json");
            var payload = locations.Select(l => new { l.RootPath, l.DisplayName, l.IsFullDrive }).ToArray();
            File.WriteAllText(backupPath, JsonSerializer.Serialize(payload, BridgeJsonOptions.Default));
        }
        catch (Exception ex)
        {
            _logger.Warn("Storage", $"Failed to write config-backup.json: {ex.Message}");
        }
    }

    private void RebuildCorruptDatabase()
    {
        SqliteConnection.ClearAllPools();
        if (File.Exists(_factory.DatabasePath))
        {
            var corruptPath = _factory.DatabasePath + $".corrupt.{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
            File.Move(_factory.DatabasePath, corruptPath, overwrite: true);
        }
        foreach (var suffix in new[] { "-wal", "-shm" })
        {
            var aux = _factory.DatabasePath + suffix;
            if (File.Exists(aux)) File.Delete(aux);
        }

        using var conn = _factory.CreateConnection();
        EnsureSchemaMigrationsTable(conn);
        ApplyMigration001(conn);
        ApplyMigration002(conn);
        ApplyMigration003(conn);
        RestoreLocationsFromBackup(conn);
        SetCleanShutdownMarker(conn, false);
    }

    private void RestoreLocationsFromBackup(SqliteConnection conn)
    {
        var backupPath = Path.Combine(Path.GetDirectoryName(_factory.DatabasePath)!, "config-backup.json");
        if (!File.Exists(backupPath)) return;

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(backupPath));
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return;
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                var root = item.GetProperty("rootPath").GetString();
                var name = item.GetProperty("displayName").GetString();
                var full = item.GetProperty("isFullDrive").GetBoolean();
                if (string.IsNullOrWhiteSpace(root)) continue;

                using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    INSERT OR IGNORE INTO indexed_locations
                    (root_path, display_name, is_full_drive, status, created_at)
                    VALUES ($root, $name, $full, 'active', $now);
                    """;
                cmd.Parameters.AddWithValue("$root", root);
                cmd.Parameters.AddWithValue("$name", name ?? root);
                cmd.Parameters.AddWithValue("$full", full ? 1 : 0);
                cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
                cmd.ExecuteNonQuery();
            }
        }
        catch (Exception ex)
        {
            _logger.Warn("Storage", $"Failed to restore locations from config-backup.json: {ex.Message}");
        }
    }

    private static void EnsureSchemaMigrationsTable(SqliteConnection conn)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS schema_migrations (
                version INTEGER PRIMARY KEY,
                applied_at TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS app_settings (
                key TEXT PRIMARY KEY,
                value_json TEXT NOT NULL,
                updated_at TEXT NOT NULL
            );
            """;
        cmd.ExecuteNonQuery();
    }

    private static int GetCurrentVersion(SqliteConnection conn)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COALESCE(MAX(version), 0) FROM schema_migrations;";
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    private static bool WasCleanShutdown(SqliteConnection conn)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT value_json FROM app_settings WHERE key = '_clean_shutdown';";
        var res = cmd.ExecuteScalar() as string;
        return res == "true";
    }

    private static void SetCleanShutdownMarker(SqliteConnection conn, bool clean)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO app_settings (key, value_json, updated_at)
            VALUES ('_clean_shutdown', $val, $now)
            ON CONFLICT(key) DO UPDATE SET value_json = excluded.value_json, updated_at = excluded.updated_at;
            """;
        cmd.Parameters.AddWithValue("$val", clean ? "true" : "false");
        cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    private static bool RunQuickCheck(SqliteConnection conn)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "PRAGMA quick_check;";
        var res = cmd.ExecuteScalar() as string;
        return string.Equals(res, "ok", StringComparison.OrdinalIgnoreCase);
    }

    private static void ApplyMigration001(SqliteConnection conn)
    {
        using var tx = conn.BeginTransaction();
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS indexed_locations (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                root_path TEXT NOT NULL UNIQUE,
                display_name TEXT NOT NULL,
                is_full_drive INTEGER NOT NULL DEFAULT 0,
                status TEXT NOT NULL,
                last_scan_started_at TEXT NULL,
                last_scan_completed_at TEXT NULL,
                last_error TEXT NULL,
                created_at TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS location_exclusions (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                location_id INTEGER NULL REFERENCES indexed_locations(id) ON DELETE CASCADE,
                pattern TEXT NOT NULL,
                kind TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS files (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                canonical_path TEXT NOT NULL UNIQUE,
                display_path TEXT NOT NULL,
                parent_path TEXT NOT NULL,
                file_name TEXT NOT NULL,
                extension TEXT NOT NULL,
                category TEXT NOT NULL,
                is_directory INTEGER NOT NULL DEFAULT 0,
                size_bytes INTEGER NOT NULL DEFAULT 0,
                created_utc INTEGER NULL,
                modified_utc INTEGER NOT NULL,
                last_indexed_utc INTEGER NOT NULL,
                attributes INTEGER NOT NULL DEFAULT 0,
                location_id INTEGER NULL REFERENCES indexed_locations(id) ON DELETE SET NULL,
                content_status TEXT NOT NULL,
                content_error_code TEXT NULL,
                is_stale INTEGER NOT NULL DEFAULT 0
            );

            CREATE INDEX IF NOT EXISTS idx_files_name ON files(file_name COLLATE NOCASE);
            CREATE INDEX IF NOT EXISTS idx_files_ext ON files(extension);
            CREATE INDEX IF NOT EXISTS idx_files_category ON files(category);
            CREATE INDEX IF NOT EXISTS idx_files_modified ON files(modified_utc DESC);
            CREATE INDEX IF NOT EXISTS idx_files_parent ON files(parent_path COLLATE NOCASE);
            CREATE INDEX IF NOT EXISTS idx_files_status ON files(content_status);
            CREATE INDEX IF NOT EXISTS idx_files_location ON files(location_id);

            CREATE TABLE IF NOT EXISTS favorites (
                file_id INTEGER PRIMARY KEY REFERENCES files(id) ON DELETE CASCADE,
                created_at TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS recent_searches (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                query TEXT NOT NULL UNIQUE,
                last_used_utc INTEGER NOT NULL
            );

            CREATE TABLE IF NOT EXISTS indexing_jobs (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                location_id INTEGER NULL REFERENCES indexed_locations(id) ON DELETE CASCADE,
                job_type TEXT NOT NULL,
                state TEXT NOT NULL,
                discovered_count INTEGER NOT NULL DEFAULT 0,
                processed_count INTEGER NOT NULL DEFAULT 0,
                skipped_count INTEGER NOT NULL DEFAULT 0,
                error_count INTEGER NOT NULL DEFAULT 0,
                started_at TEXT NOT NULL,
                finished_at TEXT NULL
            );

            CREATE TABLE IF NOT EXISTS indexing_events (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                location_id INTEGER NULL REFERENCES indexed_locations(id) ON DELETE SET NULL,
                file_id INTEGER NULL REFERENCES files(id) ON DELETE SET NULL,
                severity TEXT NOT NULL,
                code TEXT NOT NULL,
                message TEXT NOT NULL,
                created_at TEXT NOT NULL
            );

            INSERT OR IGNORE INTO schema_migrations (version, applied_at)
            VALUES (1, $now);
            """;
        cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
        cmd.ExecuteNonQuery();
        tx.Commit();
    }

    private static void ApplyMigration002(SqliteConnection conn)
    {
        using var tx = conn.BeginTransaction();
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS file_contents (
                file_id INTEGER PRIMARY KEY REFERENCES files(id) ON DELETE CASCADE,
                extracted_text TEXT NOT NULL,
                char_count INTEGER NOT NULL,
                extracted_utc INTEGER NOT NULL
            );

            CREATE VIRTUAL TABLE IF NOT EXISTS file_content_fts USING fts5(
                extracted_text,
                content='file_contents',
                content_rowid='file_id',
                tokenize='unicode61 remove_diacritics 1'
            );

            CREATE VIRTUAL TABLE IF NOT EXISTS files_name_fts USING fts5(
                file_name,
                content='files',
                content_rowid='id',
                tokenize='trigram'
            );

            CREATE TRIGGER IF NOT EXISTS trg_file_contents_ai AFTER INSERT ON file_contents BEGIN
                INSERT INTO file_content_fts(rowid, extracted_text) VALUES (new.file_id, new.extracted_text);
            END;

            CREATE TRIGGER IF NOT EXISTS trg_file_contents_ad AFTER DELETE ON file_contents BEGIN
                INSERT INTO file_content_fts(file_content_fts, rowid, extracted_text) VALUES ('delete', old.file_id, old.extracted_text);
            END;

            CREATE TRIGGER IF NOT EXISTS trg_file_contents_au AFTER UPDATE ON file_contents BEGIN
                INSERT INTO file_content_fts(file_content_fts, rowid, extracted_text) VALUES ('delete', old.file_id, old.extracted_text);
                INSERT INTO file_content_fts(rowid, extracted_text) VALUES (new.file_id, new.extracted_text);
            END;

            CREATE TRIGGER IF NOT EXISTS trg_files_ai AFTER INSERT ON files BEGIN
                INSERT INTO files_name_fts(rowid, file_name) VALUES (new.id, new.file_name);
            END;

            CREATE TRIGGER IF NOT EXISTS trg_files_ad AFTER DELETE ON files BEGIN
                INSERT INTO files_name_fts(files_name_fts, rowid, file_name) VALUES ('delete', old.id, old.file_name);
            END;

            CREATE TRIGGER IF NOT EXISTS trg_files_au AFTER UPDATE OF file_name ON files BEGIN
                INSERT INTO files_name_fts(files_name_fts, rowid, file_name) VALUES ('delete', old.id, old.file_name);
                INSERT INTO files_name_fts(rowid, file_name) VALUES (new.id, new.file_name);
            END;

            -- Backfill any pre-existing files from v1
            INSERT INTO files_name_fts(rowid, file_name)
            SELECT id, file_name FROM files
            WHERE id NOT IN (SELECT rowid FROM files_name_fts);

            INSERT OR IGNORE INTO schema_migrations (version, applied_at)
            VALUES (2, $now);
            """;
        cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
        cmd.ExecuteNonQuery();
        tx.Commit();
    }

    private static void ApplyMigration003(SqliteConnection conn)
    {
        using var tx = conn.BeginTransaction();
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            CREATE INDEX IF NOT EXISTS idx_files_stale_cat_ext_mod
            ON files(is_stale, category, extension, modified_utc DESC);

            INSERT OR IGNORE INTO schema_migrations (version, applied_at)
            VALUES (3, $now);
            """;
        cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
        cmd.ExecuteNonQuery();
        tx.Commit();
    }
}
