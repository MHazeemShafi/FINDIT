using FindIt.Storage.Models;
using Microsoft.Data.Sqlite;

namespace FindIt.Storage.Repositories;

public sealed class FavoritesRepository
{
    private readonly SqliteConnectionFactory _factory;
    private readonly SemaphoreSlim _writerLock;

    public FavoritesRepository(SqliteConnectionFactory factory, SemaphoreSlim writerLock)
    {
        _factory = factory;
        _writerLock = writerLock;
    }

    public async Task SetFavoriteAsync(long fileId, bool isFavorite, CancellationToken ct = default)
    {
        await _writerLock.WaitAsync(ct);
        try
        {
            using var conn = _factory.CreateConnection();
            using var cmd = conn.CreateCommand();
            if (isFavorite)
            {
                cmd.CommandText = """
                    INSERT OR IGNORE INTO favorites (file_id, created_at)
                    VALUES ($id, $now);
                    """;
                cmd.Parameters.AddWithValue("$id", fileId);
                cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
            }
            else
            {
                cmd.CommandText = "DELETE FROM favorites WHERE file_id = $id;";
                cmd.Parameters.AddWithValue("$id", fileId);
            }
            await cmd.ExecuteNonQueryAsync(ct);
        }
        finally
        {
            _writerLock.Release();
        }
    }

    public async Task<IReadOnlyList<FileMetadataRecord>> ListFavoritesAsync(CancellationToken ct = default)
    {
        using var conn = _factory.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT f.id, f.canonical_path, f.display_path, f.parent_path, f.file_name, f.extension,
                   f.category, f.is_directory, f.size_bytes, f.created_utc, f.modified_utc,
                   f.last_indexed_utc, f.attributes, f.location_id, f.content_status, f.content_error_code, f.is_stale
            FROM favorites fav
            JOIN files f ON f.id = fav.file_id
            WHERE f.is_stale = 0
            ORDER BY fav.created_at DESC;
            """;

        var list = new List<FileMetadataRecord>();
        using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            list.Add(new FileMetadataRecord(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetString(4),
                reader.GetString(5),
                reader.GetString(6),
                reader.GetInt32(7) != 0,
                reader.GetInt64(8),
                reader.IsDBNull(9) ? null : reader.GetInt64(9),
                reader.GetInt64(10),
                reader.GetInt64(11),
                reader.GetInt32(12),
                reader.IsDBNull(13) ? null : reader.GetInt64(13),
                reader.GetString(14),
                reader.IsDBNull(15) ? null : reader.GetString(15),
                reader.GetInt32(16) != 0
            ));
        }
        return list;
    }

    public async Task<HashSet<long>> GetFavoriteIdsAsync(CancellationToken ct = default)
    {
        using var conn = _factory.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT file_id FROM favorites;";
        var set = new HashSet<long>();
        using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct)) set.Add(reader.GetInt64(0));
        return set;
    }

    public async Task ClearAsync(CancellationToken ct = default)
    {
        await _writerLock.WaitAsync(ct);
        try
        {
            using var conn = _factory.CreateConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM favorites;";
            await cmd.ExecuteNonQueryAsync(ct);
        }
        finally
        {
            _writerLock.Release();
        }
    }
}
