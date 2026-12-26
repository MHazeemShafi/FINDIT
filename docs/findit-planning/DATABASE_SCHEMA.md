# FindIt — Database Design (SQLite & FTS5)

> **Engine:** SQLite via `Microsoft.Data.Sqlite` + `SQLitePCLRaw.bundle_e_sqlite3` (FTS5 included out of the box).  
> **Location:** `%LocalAppData%\FindIt\index.db` (configurable in Advanced Settings with validation).

---

## 1. Entity Relationship Diagram

```mermaid
erDiagram
    indexed_locations ||--o{ location_exclusions : has
    indexed_locations ||--o{ indexing_jobs : runs
    indexed_locations ||--o{ indexing_events : logs
    files ||--o| file_contents : stores
    files ||--o| favorites : marked
    files ||--o{ indexing_events : references
    file_contents ||--|| file_content_fts : "FTS5 unicode61"
    files ||--|| files_name_fts : "FTS5 trigram"
```

---

## 2. Core SQLite Configuration

Applied on every connection open:
- `PRAGMA journal_mode = WAL;` — Enables concurrent reads (search UI) while the background indexer writes.
- `PRAGMA synchronous = NORMAL;` — Safe with WAL against app crashes while avoiding per-commit fsync bottlenecks.
- `PRAGMA busy_timeout = 5000;` — Prevents transient `SQLITE_BUSY` errors.
- `PRAGMA foreign_keys = ON;` — Enforces referential integrity.
- `PRAGMA temp_store = MEMORY;` — Faster sorting/FTS5 merges.
- **Concurrency Model:** One serialized writer (`Channel<DbWriteBatch>` committing batches of 200–500 rows per transaction) + pooled read-only connections for search & UI queries.

---

## 3. Proposed Schema (DDL)

```sql
CREATE TABLE schema_migrations (
    version INTEGER PRIMARY KEY,
    applied_at TEXT NOT NULL
);

CREATE TABLE app_settings (
    key TEXT PRIMARY KEY,
    value_json TEXT NOT NULL,
    updated_at TEXT NOT NULL
);

CREATE TABLE indexed_locations (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    root_path TEXT NOT NULL UNIQUE,        -- Canonical normalized path (e.g. C:\Users\Name\Documents)
    display_name TEXT NOT NULL,
    is_full_drive INTEGER NOT NULL DEFAULT 0,
    status TEXT NOT NULL,                  -- active | paused | scanning | offline | error
    last_scan_started_at TEXT NULL,
    last_scan_completed_at TEXT NULL,
    last_error TEXT NULL,
    created_at TEXT NOT NULL
);

CREATE TABLE location_exclusions (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    location_id INTEGER NULL REFERENCES indexed_locations(id) ON DELETE CASCADE, -- NULL = global rule
    pattern TEXT NOT NULL,                 -- Subfolder path or glob (e.g. node_modules, *.tmp)
    kind TEXT NOT NULL                     -- folder | glob
);

CREATE TABLE files (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    canonical_path TEXT NOT NULL UNIQUE,   -- Lowercase/normalized for Windows NTFS case-insensitivity
    display_path TEXT NOT NULL,            -- Original casing for UI display
    parent_path TEXT NOT NULL,
    file_name TEXT NOT NULL,
    extension TEXT NOT NULL,               -- Lowercase without dot (e.g. "pdf"), "" for none/folder
    category TEXT NOT NULL,                -- folder | document | code | text | image | other
    is_directory INTEGER NOT NULL DEFAULT 0,
    size_bytes INTEGER NOT NULL DEFAULT 0,
    created_utc INTEGER NULL,              -- Unix epoch ticks/ms
    modified_utc INTEGER NOT NULL,
    last_indexed_utc INTEGER NOT NULL,
    volume_serial INTEGER NULL,            -- Windows volume serial for identity tracking
    file_index_high INTEGER NULL,          -- NTFS FileId high/low when available
    file_index_low INTEGER NULL,
    content_status TEXT NOT NULL,          -- not_indexed | queued | extracting | indexed_metadata | indexed_content | skipped | unsupported | permission_denied | failed | unavailable | stale
    content_error_code TEXT NULL,
    is_stale INTEGER NOT NULL DEFAULT 0
);

CREATE INDEX idx_files_name ON files(file_name COLLATE NOCASE);
CREATE INDEX idx_files_ext ON files(extension);
CREATE INDEX idx_files_category ON files(category);
CREATE INDEX idx_files_modified ON files(modified_utc DESC);
CREATE INDEX idx_files_parent ON files(parent_path COLLATE NOCASE);
CREATE INDEX idx_files_status ON files(content_status);

-- Separate extracted text storage (also serves as external content source for FTS5)
CREATE TABLE file_contents (
    file_id INTEGER PRIMARY KEY REFERENCES files(id) ON DELETE CASCADE,
    extracted_text TEXT NOT NULL,          -- Capped (e.g., max 500 KB per file)
    char_count INTEGER NOT NULL,
    extracted_utc INTEGER NOT NULL
);

-- FTS5 Full-Text Search (unicode61 with diacritic removal)
CREATE VIRTUAL TABLE file_content_fts USING fts5(
    extracted_text,
    content='file_contents',
    content_rowid='file_id',
    tokenize='unicode61 remove_diacritics 1'
);

-- FTS5 Trigram index for fast filename substring & fuzzy candidate retrieval
CREATE VIRTUAL TABLE files_name_fts USING fts5(
    file_name,
    content='files',
    content_rowid='id',
    tokenize='trigram'
);

CREATE TABLE favorites (
    file_id INTEGER PRIMARY KEY REFERENCES files(id) ON DELETE CASCADE,
    created_at TEXT NOT NULL
);

CREATE TABLE recent_searches (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    query TEXT NOT NULL UNIQUE,
    last_used_utc INTEGER NOT NULL
);

CREATE TABLE indexing_jobs (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    location_id INTEGER NULL REFERENCES indexed_locations(id) ON DELETE CASCADE,
    job_type TEXT NOT NULL,                -- initial | rescan | reconciliation
    state TEXT NOT NULL,                   -- running | paused | completed | cancelled | failed
    discovered_count INTEGER NOT NULL DEFAULT 0,
    processed_count INTEGER NOT NULL DEFAULT 0,
    extracted_count INTEGER NOT NULL DEFAULT 0,
    skipped_count INTEGER NOT NULL DEFAULT 0,
    error_count INTEGER NOT NULL DEFAULT 0,
    started_at TEXT NOT NULL,
    finished_at TEXT NULL
);

CREATE TABLE indexing_events (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    location_id INTEGER NULL REFERENCES indexed_locations(id) ON DELETE SET NULL,
    file_id INTEGER NULL REFERENCES files(id) ON DELETE SET NULL,
    severity TEXT NOT NULL,                -- info | warning | error
    code TEXT NOT NULL,
    message TEXT NOT NULL,                 -- Safe message (no file content)
    created_at TEXT NOT NULL
);
```

---

## 4. FTS5 Synchronization & Storage Trade-offs

- **Synchronization:** Use explicit SQLite triggers (`AFTER INSERT`, `AFTER UPDATE`, `AFTER DELETE` on `file_contents` and `files`) so FTS5 virtual tables stay atomically synchronized within the same transaction as the base tables.
- **Retaining `extracted_text` vs. Contentless FTS5:**
  - *Decision:* Retain `extracted_text` (capped at 500 KB/file) in `file_contents` using external-content FTS5 (`content='file_contents'`).
  - *Why:* External-content FTS5 avoids duplicating the text inside FTS5's `doclist` storage *and* allows instant snippet generation (`snippet()`) + Expanded Preview without re-parsing large PDFs/DOCX files on every click.
  - *Trade-off:* Increases `index.db` size compared to metadata-only indexing, mitigated by the 500 KB per-file cap and excluding binary/archive files.
- **Overlapping Roots:** Because `files.canonical_path` is `UNIQUE`, overlapping indexed folders (e.g., `C:\Users\Alex` and `C:\Users\Alex\Documents`) share one `files` row. Removing a location only deletes `files` rows whose `canonical_path` is **not** covered by any remaining active `indexed_locations.root_path`.

---

## 5. Recovery, Migrations, and Rebuild

- **Migrations:** Sequential forward-only SQL scripts embedded as resources, executed inside a transaction on startup with automatic pre-migration backup (`index.db.bak`).
- **Unclean Shutdown & Corruption Recovery:**
  - Track clean-exit state; if the previous shutdown was unclean, run `PRAGMA quick_check` on startup.
  - Maintain a lightweight JSON mirror (`%LocalAppData%\FindIt\config-backup.json`) of `indexed_locations`, `location_exclusions`, `app_settings`, and `favorites` (paths).
  - If `index.db` fails integrity checks or throws `SQLITE_CORRUPT`, surface a clear non-crashing error state with a one-click **Rebuild Index** action that renames the corrupt DB (`index.db.corrupt`), recreates a fresh schema, restores locations/settings from `config-backup.json`, and restarts indexing.
- **Stale Cleanup:** Reconciliation marks missing files `is_stale = 1` and prunes them after verification, cascading cleanly to `file_contents`, `favorites`, and FTS5.
