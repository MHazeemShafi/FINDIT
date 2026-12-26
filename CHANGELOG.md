# Changelog

All notable changes to FindIt are documented in this file.

## [0.5.0-beta.1] — Feature-Complete Beta

### Added
- **Desktop Shell & Floating Spotlight UI:** Pre-warmed `FloatingSearchWindow` with Windows 11 DWM Acrylic, `Alt + Space` global shortcut, `PerMonitorV2` active-monitor placement, `MainWindow`, system tray (`H.NotifyIcon.Wpf`), single-instance named pipe, and System/Dark/Light themes.
- **Filesystem Discovery & Monitoring:** Iterative BFS discovery, `ExclusionPolicy`, `FileSystemWatcher` with debouncing and overflow recovery, periodic 6-hour reconciliation, and crash/restart job recovery.
- **SQLite Storage & FTS5:** WAL-mode SQLite (`Microsoft.Data.Sqlite 10.0.16` + `SQLitePCLRaw.bundle_e_sqlite3 3.0.5`), schema v3 migrations, `files_name_fts` (`trigram`), `file_content_fts` (`unicode61 remove_diacritics 1`), and automatic corruption rebuild from `config-backup.json`.
- **Content Extraction:** Read-only extractors for TXT, MD, HTML/CSS/JS/TS/JSON/XML, Python/Java/C/C++/C#/SQL, PDF (`PdfPig 0.1.16`), and DOCX/PPTX/XLSX (`DocumentFormat.OpenXml 3.5.1`) with batched `ContentExtractionWorker`.
- **Search & Previews:** Query parser (`type:`, `ext:`, `in:`, `size:`, `modified:`, `name:`, `content:`, `is:favorite`), bounded Damerau-Levenshtein fuzzy matcher, 7-tier deterministic ranker, Compact & Expanded plain-text previews, Favorites, and Recent Searches.
- **Management & Onboarding:** 7-step First-Run Onboarding Wizard, complete Settings (General, Appearance, Search, Indexing, Shortcuts, Privacy, Diagnostics), and Velopack installer + Portable ZIP packaging.
