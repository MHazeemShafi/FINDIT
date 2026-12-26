using Microsoft.Data.Sqlite;

namespace FindIt.Storage.Repositories;

public sealed record RecentSearchRecord(long Id, string Query, long LastUsedUtc);

public sealed class RecentSearchesRepository
{
    private readonly SqliteConnectionFactory _factory;
    private readonly SemaphoreSlim _writerLock;

    public RecentSearchesRepository(SqliteConnectionFactory factory, SemaphoreSlim writerLock)
    {
        _factory = factory;
        _writerLock = writerLock;
    }

    public async Task RecordAsync(string query, CancellationToken ct = default)
    {
        var trimmed = query.Trim();
        if (string.IsNullOrWhiteSpace(trimmed)) return;

        await _writerLock.WaitAsync(ct);
        try
        {
            using var conn = _factory.CreateConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO recent_searches (query, last_used_utc)
                VALUES ($q, $now)
                ON CONFLICT(query) DO UPDATE SET last_used_utc = excluded.last_used_utc;
                """;
            cmd.Parameters.AddWithValue("$q", trimmed);
            cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            await cmd.ExecuteNonQueryAsync(ct);
        }
        finally
        {
            _writerLock.Release();
        }
    }

    public async Task<IReadOnlyList<RecentSearchRecord>> ListAsync(int limit = 10, CancellationToken ct = default)
    {
        using var conn = _factory.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, query, last_used_utc
            FROM recent_searches
            ORDER BY last_used_utc DESC
            LIMIT $limit;
            """;
        cmd.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 50));

        var list = new List<RecentSearchRecord>();
        using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            list.Add(new RecentSearchRecord(reader.GetInt64(0), reader.GetString(1), reader.GetInt64(2)));
        }
        return list;
    }

    public async Task RemoveAsync(long id, CancellationToken ct = default)
    {
        await _writerLock.WaitAsync(ct);
        try
        {
            using var conn = _factory.CreateConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM recent_searches WHERE id = $id;";
            cmd.Parameters.AddWithValue("$id", id);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        finally
        {
            _writerLock.Release();
        }
    }

    public async Task ClearAsync(CancellationToken ct = default)
    {
        await _writerLock.WaitAsync(ct);
        try
        {
            using var conn = _factory.CreateConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM recent_searches;";
            await cmd.ExecuteNonQueryAsync(ct);
        }
        finally
        {
            _writerLock.Release();
        }
    }
}
