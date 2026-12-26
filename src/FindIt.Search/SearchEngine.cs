using System.Diagnostics;
using System.IO;
using System.Text;
using FindIt.Storage;
using FindIt.Storage.Models;
using FindIt.Storage.Repositories;
using Microsoft.Data.Sqlite;

namespace FindIt.Search;

public sealed class SearchEngine
{
    private const string MarkStart = "\uE001";
    private const string MarkEnd = "\uE002";

    private readonly SqliteConnectionFactory _factory;
    private readonly FavoritesRepository _favRepo;

    public SearchEngine(SqliteConnectionFactory factory, FavoritesRepository favRepo)
    {
        _factory = factory;
        _favRepo = favRepo;
    }

    public async Task<SearchResultPayload> SearchAsync(
        long queryId,
        string rawQuery,
        int limit = 50,
        CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var parsed = SearchQueryParser.Parse(rawQuery);
        if (parsed.IsEmpty)
        {
            return new SearchResultPayload(queryId, [], 0, 0, null);
        }

        var favoriteIds = await _favRepo.GetFavoriteIdsAsync(ct);
        using var conn = _factory.CreateConnection();

        var candidates = new Dictionary<long, CandidateMatch>();

        // 1. Filename / Metadata retrieval
        await RetrieveFilenameCandidatesAsync(conn, parsed, candidates, ct);

        // 2. FTS5 Content retrieval (skip if name-only or 1-char general query)
        bool hasContentQuery = parsed.ContentTerms.Count > 0 ||
                               parsed.ExactPhrases.Count > 0 ||
                               parsed.GeneralTerms.Any(t => t.Length >= 2);
        if (hasContentQuery && parsed.NameTerms.Count == 0)
        {
            await RetrieveContentCandidatesAsync(conn, parsed, candidates, ct);
        }

        // 3. Typo-tolerant Fuzzy Filename stage (only for general/name tokens >= 3 chars)
        var fuzzyTokens = parsed.GeneralTerms.Concat(parsed.NameTerms).Where(t => t.Length >= 3).ToList();
        if (fuzzyTokens.Count > 0 && candidates.Count < 40)
        {
            await RetrieveFuzzyCandidatesAsync(conn, parsed, fuzzyTokens, candidates, ct);
        }

        // 4. Score, Rank, and Build Highlights
        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var highlightTerms = parsed.GeneralTerms
            .Concat(parsed.NameTerms)
            .Concat(parsed.ContentTerms)
            .Concat(parsed.ExactPhrases)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var ranked = candidates.Values
            .Select(c => BuildResultItem(c, parsed, favoriteIds.Contains(c.File.Id), nowMs, highlightTerms))
            .OrderBy(r => r.MatchTier)
            .ThenByDescending(r => r.Score)
            .ThenByDescending(r => r.ModifiedUtc)
            .ThenBy(r => r.FileName, StringComparer.OrdinalIgnoreCase)
            .Take(Math.Clamp(limit, 1, 100))
            .ToList();

        sw.Stop();
        return new SearchResultPayload(
            queryId,
            ranked,
            candidates.Count,
            Math.Round(sw.Elapsed.TotalMilliseconds, 2),
            parsed.ParseHint);
    }

    private static async Task RetrieveFilenameCandidatesAsync(
        SqliteConnection conn,
        ParsedQuery q,
        Dictionary<long, CandidateMatch> candidates,
        CancellationToken ct)
    {
        var (filterSql, filterParams) = BuildFilterSql(q, "f");
        var nameTokens = q.GeneralTerms.Concat(q.NameTerms).ToList();

        using var cmd = conn.CreateCommand();
        var where = new List<string> { "f.is_stale = 0" };
        if (!string.IsNullOrEmpty(filterSql)) where.Add(filterSql);

        if (nameTokens.Count > 0)
        {
            var tokenClauses = new List<string>();
            for (int i = 0; i < nameTokens.Count; i++)
            {
                string t = nameTokens[i];
                string p = $"$nt{i}";
                if (t.Length >= 3)
                {
                    tokenClauses.Add($"(f.id IN (SELECT rowid FROM files_name_fts WHERE files_name_fts MATCH {p}) OR f.file_name LIKE {p} || '%' COLLATE NOCASE)");
                    cmd.Parameters.AddWithValue(p, $"\"{EscapeFtsToken(t)}\"");
                }
                else
                {
                    tokenClauses.Add($"f.file_name LIKE {p} COLLATE NOCASE");
                    cmd.Parameters.AddWithValue(p, $"%{EscapeLike(t)}%");
                }
            }
            where.Add(string.Join(" AND ", tokenClauses));
        }
        else if (!q.HasAnyFilters && q.ExactPhrases.Count == 0 && q.ContentTerms.Count == 0)
        {
            return;
        }
        else if (!q.HasAnyFilters)
        {
            // Content-only or phrase-only query: skip broad metadata scan
            return;
        }

        cmd.CommandText = $"""
            SELECT f.id, f.canonical_path, f.display_path, f.parent_path, f.file_name, f.extension,
                   f.category, f.is_directory, f.size_bytes, f.created_utc, f.modified_utc,
                   f.last_indexed_utc, f.attributes, f.location_id, f.content_status, f.content_error_code, f.is_stale
            FROM files f
            WHERE {string.Join(" AND ", where)}
            LIMIT 250;
            """;
        foreach (var (k, v) in filterParams) cmd.Parameters.AddWithValue(k, v);

        using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            ct.ThrowIfCancellationRequested();
            var file = ReadFile(reader);
            candidates[file.Id] = new CandidateMatch(file);
        }
    }

    private static async Task RetrieveContentCandidatesAsync(
        SqliteConnection conn,
        ParsedQuery q,
        Dictionary<long, CandidateMatch> candidates,
        CancellationToken ct)
    {
        var ftsParts = new List<string>();
        foreach (var phrase in q.ExactPhrases)
        {
            ftsParts.Add($"\"{EscapeFtsToken(phrase)}\"");
        }
        foreach (var term in q.ContentTerms.Concat(q.GeneralTerms.Where(t => t.Length >= 2)))
        {
            string clean = EscapeFtsToken(term);
            if (term.Length >= 3) ftsParts.Add($"\"{clean}\"*");
            else ftsParts.Add($"\"{clean}\"");
        }

        if (ftsParts.Count == 0) return;

        // Primary AND query
        string andQuery = string.Join(" ", ftsParts);
        int found = await ExecuteFtsContentQueryAsync(conn, q, andQuery, isExactPhrase: q.ExactPhrases.Count > 0, candidates, ct);

        // Fallback to OR for unquoted multi-word queries if AND returned 0 hits
        if (found == 0 && q.ExactPhrases.Count == 0 && ftsParts.Count > 1)
        {
            string orQuery = string.Join(" OR ", ftsParts);
            await ExecuteFtsContentQueryAsync(conn, q, orQuery, isExactPhrase: false, candidates, ct);
        }
    }

    private static async Task<int> ExecuteFtsContentQueryAsync(
        SqliteConnection conn,
        ParsedQuery q,
        string ftsMatchExpr,
        bool isExactPhrase,
        Dictionary<long, CandidateMatch> candidates,
        CancellationToken ct)
    {
        var (filterSql, filterParams) = BuildFilterSql(q, "f");
        string extraWhere = string.IsNullOrEmpty(filterSql) ? string.Empty : $" AND {filterSql}";

        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"""
            SELECT f.id, f.canonical_path, f.display_path, f.parent_path, f.file_name, f.extension,
                   f.category, f.is_directory, f.size_bytes, f.created_utc, f.modified_utc,
                   f.last_indexed_utc, f.attributes, f.location_id, f.content_status, f.content_error_code, f.is_stale,
                   bm25(file_content_fts) AS rank,
                   snippet(file_content_fts, 0, '{MarkStart}', '{MarkEnd}', '…', 20) AS snip
            FROM file_content_fts
            JOIN files f ON f.id = file_content_fts.rowid
            WHERE file_content_fts MATCH $fts
              AND f.is_stale = 0
              {extraWhere}
            ORDER BY rank
            LIMIT 100;
            """;
        cmd.Parameters.AddWithValue("$fts", ftsMatchExpr);
        foreach (var (k, v) in filterParams) cmd.Parameters.AddWithValue(k, v);

        int count = 0;
        try
        {
            using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                ct.ThrowIfCancellationRequested();
                count++;
                var file = ReadFile(reader);
                double bm25 = reader.GetDouble(17);
                string snippet = reader.IsDBNull(18) ? string.Empty : reader.GetString(18);

                if (!candidates.TryGetValue(file.Id, out var cand))
                {
                    cand = new CandidateMatch(file);
                    candidates[file.Id] = cand;
                }
                cand.ContentMatched = true;
                cand.ExactPhraseMatched = isExactPhrase;
                cand.ContentBm25 = bm25;
                cand.RawSnippet = snippet;
            }
        }
        catch (SqliteException)
        {
            // Graceful fallback if FTS5 rejects an unusual token
        }
        return count;
    }

    private static async Task RetrieveFuzzyCandidatesAsync(
        SqliteConnection conn,
        ParsedQuery q,
        List<string> fuzzyTokens,
        Dictionary<long, CandidateMatch> candidates,
        CancellationToken ct)
    {
        var (filterSql, filterParams) = BuildFilterSql(q, "f");
        string extraWhere = string.IsNullOrEmpty(filterSql) ? string.Empty : $" AND {filterSql}";
        string primaryToken = fuzzyTokens[0];
        int maxDist = FuzzyMatcher.MaxAllowedDistance(primaryToken.Length);

        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"""
            SELECT f.id, f.canonical_path, f.display_path, f.parent_path, f.file_name, f.extension,
                   f.category, f.is_directory, f.size_bytes, f.created_utc, f.modified_utc,
                   f.last_indexed_utc, f.attributes, f.location_id, f.content_status, f.content_error_code, f.is_stale
            FROM files f
            WHERE f.is_stale = 0
              AND LENGTH(f.file_name) BETWEEN $minLen AND $maxLen
              {extraWhere}
            LIMIT 1500;
            """;
        cmd.Parameters.AddWithValue("$minLen", Math.Max(1, primaryToken.Length - maxDist));
        cmd.Parameters.AddWithValue("$maxLen", primaryToken.Length + maxDist + 16);
        foreach (var (k, v) in filterParams) cmd.Parameters.AddWithValue(k, v);

        using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            ct.ThrowIfCancellationRequested();
            var file = ReadFile(reader);
            if (candidates.ContainsKey(file.Id)) continue;

            double fuzzyScore = FuzzyMatcher.ScoreFilename(primaryToken, file.FileName);
            if (fuzzyScore > 0)
            {
                var cand = new CandidateMatch(file) { FuzzyScore = fuzzyScore };
                candidates[file.Id] = cand;
            }
        }
    }

    private static SearchResultItem BuildResultItem(
        CandidateMatch cand,
        ParsedQuery q,
        bool isFavorite,
        long nowMs,
        List<string> highlightTerms)
    {
        var file = cand.File;
        string nameNoExt = Path.GetFileNameWithoutExtension(file.FileName);
        var nameTokens = q.GeneralTerms.Concat(q.NameTerms).ToList();
        string joinedQuery = string.Join(" ", nameTokens);

        int tier;
        double score;
        string explanation;

        if (nameTokens.Count > 0 &&
            (file.FileName.Equals(joinedQuery, StringComparison.OrdinalIgnoreCase) ||
             nameNoExt.Equals(joinedQuery, StringComparison.OrdinalIgnoreCase)))
        {
            tier = 1;
            score = 100.0;
            explanation = "Exact filename match";
        }
        else if (nameTokens.Count > 0 && file.FileName.StartsWith(joinedQuery, StringComparison.OrdinalIgnoreCase))
        {
            tier = 2;
            score = 90.0;
            explanation = "Filename starts with query";
        }
        else if (nameTokens.Count > 0 && nameTokens.All(t => file.FileName.Contains(t, StringComparison.OrdinalIgnoreCase)))
        {
            tier = 3;
            score = 80.0;
            explanation = "Filename contains query";
        }
        else if (cand.ContentMatched && cand.ExactPhraseMatched)
        {
            tier = 4;
            score = 70.0 + Math.Min(9.0, Math.Abs(cand.ContentBm25));
            explanation = "Exact phrase in content";
        }
        else if (cand.ContentMatched)
        {
            tier = 5;
            score = 60.0 + Math.Min(9.0, Math.Abs(cand.ContentBm25));
            explanation = "Content contains terms";
        }
        else if (cand.FuzzyScore > 0)
        {
            tier = 6;
            score = 50.0 + cand.FuzzyScore * 5.0;
            explanation = "Similar filename (fuzzy)";
        }
        else
        {
            tier = 7;
            score = 40.0;
            explanation = "Metadata / filter match";
        }

        // Controlled tie-breakers (never overpower tiers)
        double ageDays = Math.Max(0, (nowMs - file.ModifiedUtc) / 86_400_000.0);
        score += 2.0 / (1.0 + ageDays / 30.0);
        if (isFavorite) score += 1.5;

        var nameHighlights = BuildTextHighlights(file.FileName, highlightTerms);
        var contentSnippet = cand.ContentMatched && !string.IsNullOrEmpty(cand.RawSnippet)
            ? ParseSentinelSnippet(cand.RawSnippet)
            : [];

        return new SearchResultItem(
            FileId: file.Id,
            FileName: file.FileName,
            DisplayPath: file.DisplayPath,
            ParentPath: file.ParentPath,
            Extension: file.Extension,
            Category: file.Category,
            IsDirectory: file.IsDirectory,
            SizeBytes: file.SizeBytes,
            ModifiedUtc: file.ModifiedUtc,
            ContentStatus: file.ContentStatus,
            IsFavorite: isFavorite,
            MatchTier: tier,
            Score: Math.Round(score, 3),
            MatchExplanation: explanation,
            NameHighlights: nameHighlights,
            ContentSnippet: contentSnippet
        );
    }

    public static IReadOnlyList<SnippetSegment> BuildTextHighlights(string text, IReadOnlyList<string> terms)
    {
        if (string.IsNullOrEmpty(text) || terms.Count == 0) return [new SnippetSegment(text, false)];

        var ranges = new List<(int Start, int End)>();
        foreach (var term in terms)
        {
            if (string.IsNullOrEmpty(term)) continue;
            int idx = 0;
            while ((idx = text.IndexOf(term, idx, StringComparison.OrdinalIgnoreCase)) >= 0)
            {
                ranges.Add((idx, idx + term.Length));
                idx += term.Length;
            }
        }

        if (ranges.Count == 0) return [new SnippetSegment(text, false)];

        ranges.Sort((a, b) => a.Start.CompareTo(b.Start));
        var merged = new List<(int Start, int End)>();
        foreach (var r in ranges)
        {
            if (merged.Count == 0 || r.Start > merged[^1].End) merged.Add(r);
            else merged[^1] = (merged[^1].Start, Math.Max(merged[^1].End, r.End));
        }

        var segments = new List<SnippetSegment>();
        int cursor = 0;
        foreach (var (start, end) in merged)
        {
            if (start > cursor) segments.Add(new SnippetSegment(text[cursor..start], false));
            segments.Add(new SnippetSegment(text[start..end], true));
            cursor = end;
        }
        if (cursor < text.Length) segments.Add(new SnippetSegment(text[cursor..], false));
        return segments;
    }

    private static IReadOnlyList<SnippetSegment> ParseSentinelSnippet(string raw)
    {
        var segments = new List<SnippetSegment>();
        int idx = 0;
        while (idx < raw.Length)
        {
            int s = raw.IndexOf(MarkStart, idx, StringComparison.Ordinal);
            if (s < 0)
            {
                segments.Add(new SnippetSegment(raw[idx..], false));
                break;
            }
            if (s > idx) segments.Add(new SnippetSegment(raw[idx..s], false));
            int e = raw.IndexOf(MarkEnd, s + MarkStart.Length, StringComparison.Ordinal);
            if (e < 0)
            {
                segments.Add(new SnippetSegment(raw[(s + MarkStart.Length)..], false));
                break;
            }
            segments.Add(new SnippetSegment(raw[(s + MarkStart.Length)..e], true));
            idx = e + MarkEnd.Length;
        }
        return segments;
    }

    private static (string Sql, List<(string Key, object Val)> Params) BuildFilterSql(ParsedQuery q, string alias)
    {
        var clauses = new List<string>();
        var prms = new List<(string, object)>();

        if (q.TypeFilter is not null)
        {
            clauses.Add($"{alias}.category = $ftype");
            prms.Add(("$ftype", q.TypeFilter));
        }
        if (q.ExtensionFilter is not null)
        {
            clauses.Add($"{alias}.extension = $fext");
            prms.Add(("$fext", q.ExtensionFilter));
        }
        if (q.LocationFilter is not null)
        {
            clauses.Add($"{alias}.parent_path LIKE $floc COLLATE NOCASE");
            prms.Add(("$floc", $"%{EscapeLike(q.LocationFilter)}%"));
        }
        if (q.MinSizeBytes.HasValue)
        {
            clauses.Add($"{alias}.size_bytes >= $fminsize");
            prms.Add(("$fminsize", q.MinSizeBytes.Value));
        }
        if (q.MaxSizeBytes.HasValue)
        {
            clauses.Add($"{alias}.size_bytes <= $fmaxsize");
            prms.Add(("$fmaxsize", q.MaxSizeBytes.Value));
        }
        if (q.ModifiedAfterUtcMs.HasValue)
        {
            clauses.Add($"{alias}.modified_utc >= $fmod");
            prms.Add(("$fmod", q.ModifiedAfterUtcMs.Value));
        }
        if (q.FavoritesOnly)
        {
            clauses.Add($"{alias}.id IN (SELECT file_id FROM favorites)");
        }

        return (string.Join(" AND ", clauses), prms);
    }

    private static string EscapeFtsToken(string token) => token.Replace("\"", "\"\"");
    private static string EscapeLike(string val) => val.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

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

    private sealed class CandidateMatch(FileMetadataRecord file)
    {
        public FileMetadataRecord File { get; } = file;
        public bool ContentMatched { get; set; }
        public bool ExactPhraseMatched { get; set; }
        public double ContentBm25 { get; set; }
        public string RawSnippet { get; set; } = string.Empty;
        public double FuzzyScore { get; set; }
    }
}
