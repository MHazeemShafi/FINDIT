# FindIt — Search Engine Specification

---

## 1. Search Pipeline

```text
Raw Query → Query Parser → Query Plan (Filters + Name Terms + Content Terms)
→ Parallel/Combined SQLite Retrieval (Filename/Metadata + FTS5 Trigram + FTS5 Content)
→ Merge & Deduplicate by fileId → Deterministic Ranker → Snippet/Highlight Builder → Top N Results
```

---

## 2. Query Grammar & Operators

Ordinary users type plain words (`quarterly report`, `database normalization`) without any syntax. Power users can combine optional operators:

| Operator | Example | Meaning |
|---|---|---|
| `type:` | `type:pdf`, `type:code`, `type:image`, `type:doc` | Filter by file category |
| `ext:` | `ext:java`, `ext:tsx` | Exact lowercase extension match |
| `in:` | `in:Downloads`, `in:"C:\Work"` | Filter by parent/root folder substring or location |
| `size:` | `size:>100MB`, `size:<500KB` | File size comparison (`B`, `KB`, `MB`, `GB`) |
| `modified:` | `modified:today`, `modified:7d`, `modified:2026-01` | Relative (`d`, `w`, `m`, `y`) or ISO date prefix |
| `name:` | `name:project` | Restrict term to filename only |
| `content:` | `content:"database connection"` | Restrict term/phrase to extracted content only |
| `is:` | `is:favorite` | Filter to favorited files |
| `"..."` | `"exact phrase"` | Exact phrase match in content or filename |

- **Parsing Rules:** Whitespace-separated tokens; quotes preserve spaces; `\` escapes quotes. Unknown operators (e.g., `foo:bar` in code searches like `http:8080`) fall back gracefully to literal text terms rather than throwing syntax errors! Invalid filter values (e.g., `size:abc`) return a non-blocking inline hint without crashing search.
- **Visual Sync:** Visual filter chips in the UI serialize to/from the same structured `SearchQuery` model so chips and typed operators stay synchronized.

---

## 3. Retrieval: Substring vs. Typo-Tolerant Fuzzy & Short Queries

### 3.1 Queries Shorter Than 3 Characters (`len < 3`)
- **Empty query (`len == 0`):** Returns Recent Searches; performs zero database search.
- **1–2 character queries (`len == 1` or `2`):** SQLite FTS5 `trigram` requires >= 3 characters and returns zero rows for shorter strings. Therefore:
  - **Filename retrieval:** Uses indexed `files.file_name LIKE 'q%' COLLATE NOCASE` (prefix) and `'%q%'` (substring) directly on the `files` table (`idx_files_name`).
  - **Content FTS5:** Skipped for 1-character queries to avoid noisy, slow corpus scans; for 2-character queries, `file_content_fts` runs only for exact whole-word tokens (not prefix wildcards).
  - **Fuzzy matching:** Disabled for `< 3` characters (edit distance 1 on a 2-char string matches too many unrelated filenames).

### 3.2 Substring Search vs. Typo-Tolerant Fuzzy Matching (`len >= 3`)
FindIt strictly separates **exact substring search** from **typo-tolerant fuzzy matching**:
- **Substring Search (Exact Contiguous Sequence):**
  - Uses `files_name_fts` (`trigram`) to find filenames containing the exact contiguous substring anywhere in the name (e.g., `auth` matches `user_auth_service.ts` and `OAuthHelper.cs`), verified with case-insensitive substring check.
- **Typo-Tolerant Fuzzy Matching (Edit-Distance Tolerance):**
  - Uses bounded **Damerau-Levenshtein** distance in C# over a bounded candidate pool (filenames sharing prefix/trigram anchors or length within `±2` of the query token):
    - `maxEditDistance = 1` for tokens of 3–6 characters (e.g., `reprt` → `report`).
    - `maxEditDistance = 2` for tokens of >= 7 characters (e.g., `normalzation` → `normalization`).
  - Fuzzy matching is **never** applied to full-text document content (only filenames), keeping latency predictable and avoiding irrelevant content noise.

### 3.3 FTS5 Ranking & Search Fallbacks
- **Full-Text Retrieval:** `file_content_fts MATCH <sanitized_fts_query>` using `unicode61 remove_diacritics 1` (handles Unicode, accent-folding, phrase `"..."`, and prefix `term*`), ranked natively with SQLite `bm25(file_content_fts)`.
- **Syntax Escaping:** Raw user punctuation and FTS5 keywords (`AND`, `OR`, `NOT`, `*`, `-`, `:`) are safely quoted/escaped unless explicitly mapped by the query parser.
- **Search Fallbacks:**
  1. If a multi-word content query with implicit `AND` returns 0 FTS5 matches, FindIt does **not** silently alter exact-phrase `"..."` queries, but for unquoted multi-word queries it can fall back to `OR` token matching with a lower relevance tier (or metadata/path match) so partial matches still surface clearly marked.
  2. If FTS5 is temporarily locked or unavailable, filename/metadata search on `files` continues working independently and surfaces a non-blocking status indicator.

---

## 4. Ranking Signals, Fuzzy Ranking & Match Explanation

Deterministic tiered scoring ensures exact and substring matches always outrank fuzzy matches, and recency never overrides strong relevance:

| Tier | Signal | Resulting `MatchExplanation` |
|---|---|---|
| **Tier 1 (Highest)** | Exact filename match (with or without extension) | `Exact filename match` |
| **Tier 2** | Filename starts with query (`prefix`) | `Filename starts with query` |
| **Tier 3** | Filename contains exact contiguous substring | `Filename contains query` |
| **Tier 4** | Exact phrase match in content (`"..."`) | `Exact phrase in content` |
| **Tier 5** | Content terms match (FTS5 `bm25` normalized score) | `Content contains terms` |
| **Tier 6 (Separate Fuzzy Tier)** | Typo-tolerant fuzzy filename match (scored by `1 - editDistance / maxLen`, edit distance 1 > edit distance 2, plus prefix-char bonus) | `Similar filename (fuzzy)` |
| **Tier 7** | Metadata match (parent folder path / extension) | `Metadata / path match` |
| **Tie-Breakers** | Controlled secondary boost (`<= 5%` of tier gap): `modified_utc` recency decay + `isFavorite` | — |

**Truthfulness Guarantee:** `MatchExplanation` is computed strictly from the field(s) that matched. A file whose content was not indexed (`unsupported`, `failed`, `indexed_metadata`) never receives a content-match badge.

---

## 5. Snippets, Stale-Response Protection & Search While Indexing

- **Outdated Result Prevention:** Every keystroke/query change increments a monotonic `queryId`. The .NET backend cancels any previous in-flight `CancellationTokenSource` before starting the new query, and the React UI discards any response where `response.data.queryId !== latestQueryIdRef.current`. Older results can **never** overwrite a newer query.
- **Snippets:** Generated via SQLite `snippet(file_content_fts, 0, '<mark_start>', '<mark_end>', '…', 24)` using internal sentinel tokens, parsed in C# into `{ text, isMatch }[]` segments. React renders `<mark>` nodes directly—never raw HTML injection.
- **Search While Indexing:** Discovery writes `files` rows in batches before content extraction finishes, so filename search works immediately and new FTS5 content becomes searchable without restarting FindIt.
