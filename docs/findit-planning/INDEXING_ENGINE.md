# FindIt — Indexing Engine Specification

---

## 1. Conceptual Pipeline

```text
Selected Locations → Discovery Queue → Exclusion & Policy Filter → File Identity/Stat Metadata
→ SQLite Batch Upsert (Filename/Metadata immediately searchable)
→ Content Extraction Queue (Bounded Concurrency) → Normalization → SQLite + FTS5 Update → Status Event
```

---

## 2. Discovery & Traversal

- **Traversal:** Iterative stack/BFS `DirectoryInfo` enumeration (`EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint }`) to handle deep trees without stack overflow and avoid symlink/junction loops.
- **Long Paths:** Support Windows extended paths (`>260` chars) via `.NET` long-path support (`longPathAware` in `app.manifest`).
- **Default Global Exclusions (User-Editable):**
  - System/OS noise: `$Recycle.Bin`, `System Volume Information`, `Windows`, `ProgramData\Microsoft`, `AppData\Local\Temp`.
  - Developer build artifacts (toggleable, excluded by default for speed): `node_modules`, `.git\objects`, `bin\Debug`, `bin\Release`, `obj`, `__pycache__`, `.venv`.
  - Temporary/lock files: `~$*` (Office lock files), `*.tmp`, `*.crdownload`, `*.part`.
- **Hidden & System Files:** Skip `FileAttributes.System` by default; `FileAttributes.Hidden` skipped by default with a Settings toggle.
- **Reparse Points & Cycles:** Never follow directory symlinks/junctions during recursive traversal; record only the link itself if appropriate, preventing infinite loops.
- **Network & Removable Drives (MVP Policy):** Local fixed NTFS/exFAT/FAT32 drives are fully supported. Removable USB drives are supported if explicitly selected, with graceful `offline` location status when disconnected. **Network UNC shares are postponed from the MVP** due to `FileSystemWatcher` unreliability and high traversal latency over SMB.

---

## 3. Incremental Monitoring & Reconciliation

`FileSystemWatcher` alone can drop events under heavy disk I/O (buffer overflow) or miss changes while FindIt is closed. FindIt uses a **hybrid strategy**:

1. **Real-Time `FileSystemWatcher`:**
   - One watcher per active `indexed_locations` root (`InternalBufferSize = 64 KB`, `IncludeSubdirectories = true`).
   - **Debouncing (500 ms–1000 ms):** Coalesces rapid `Changed` events (e.g., IDE auto-save or file download) before queuing extraction.
   - **Event Handling:**
     - `Created` / `Changed`: Stat file; if `size` or `modified_utc` changed, upsert metadata and enqueue extraction.
     - `Renamed` / `Moved`: Update `canonical_path`, `display_path`, `file_name` (and children paths if directory renamed) without re-extracting unchanged content.
     - `Deleted`: Delete or mark stale immediately.
     - `Error` (buffer overflow): Log warning and schedule a targeted reconciliation scan for that location.
2. **Periodic & Startup Reconciliation:**
   - Lightweight metadata diff scan on startup (if enabled) and configurable interval (default: every 6 hours or manual "Rescan") comparing disk `(path, size, modified_utc)` against SQLite to catch offline edits or missed watcher events.

---

## 4. Scheduling, Queues & Resource Control

- **Two-Stage Queues (`System.Threading.Channels`):**
  1. `DiscoveryQueue`: High-throughput metadata traversal; writes batches of 300 rows to SQLite so **filename search works within seconds**.
  2. `ExtractionQueue`: Bounded worker pool (`max(1, Environment.ProcessorCount / 2)` in Normal mode; `1` worker + `ThreadPriority.BelowNormal` + `10 ms` yield in Low-Resource mode).
- **Pause / Resume / Cancel:** Controlled via `CancellationTokenSource` + `ManualResetEventSlim` pause gate; checkpoints progress in `indexing_jobs`.
- **File Lock Retry Policy:** If a file is locked by another process (`IOException` sharing violation), retry with exponential backoff (`2s`, `10s`, `30s`, max 3 attempts), then mark `skipped` / `unavailable` without blocking the queue.
- **Progress & ETA:** Never fabricate a percentage during discovery when total file count is unknown (use indeterminate progress). Show determinate progress (`processed / discovered`) only after discovery completes for the active job.

---

## 5. Indexing Status Model

| Status | Meaning | Searchable? |
|---|---|---|
| `not_indexed` | Discovered, awaiting queue | No |
| `queued` | In extraction queue | Filename/Metadata only |
| `extracting` | Currently reading content | Filename/Metadata only |
| `indexed_metadata` | Metadata indexed (e.g., images, or content skipped by policy) | Filename/Metadata |
| `indexed_content` | Full text extracted & in FTS5 | Filename + Metadata + Content |
| `skipped` | Excluded by policy or size limit | Filename/Metadata (if policy) or excluded |
| `unsupported` | Binary/archive/unsupported format | Filename/Metadata |
| `permission_denied` | OS ACL denied read access | Filename/Metadata (if stat succeeded) or Event log |
| `failed` | Corrupt/encrypted/timeout during extraction | Filename/Metadata + visible error badge |
| `unavailable` | Drive offline or file missing | Marked stale until reconciled |
| `stale` | Pending removal on next reconciliation | Hidden or flagged stale |
