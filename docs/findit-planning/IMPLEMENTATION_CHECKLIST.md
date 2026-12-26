# FindIt — Post-Approval Implementation Checklist

> **Do not execute until the user approves the blueprint.**

- [x] **0. Planning & Decisions:** Architecture (Option A), MIT license, UI stack, Evergreen WebView2, 5-min query persistence, and MVP exclusions approved.
- [x] **1A. Mandatory Phase 1 PoC (Stop/Verify Gate):** Minimal WPF + Evergreen WebView2 + Windows 11 Acrylic PoC verified (`39.09 ms` avg warm open+focus, `WebView2CompositionControl` ruled out).
- [x] **1B. Solution & Desktop Shell:** `FindIt.sln`, `FindIt.Core`, `FindIt.Windows`, `FindIt.Desktop`, `FindIt.UI`, `FindIt.Core.Tests`, tray, startup registry, single-instance pipe, and hardened `v1` WebView2 bridge implemented and verified.
- [x] **4. Storage & Migrations:** `FindIt.Storage` implemented with SQLite WAL, `Pooling = false` safe handle disposal, `DatabaseMigrator` (v1 DDL + `PRAGMA quick_check` + `config-backup.json` corruption rebuild), and single-writer `SemaphoreSlim(1,1)` repositories (`IndexedLocationRepository`, `FileMetadataRepository`, `IndexingJobRepository`).
- [x] **5. Indexing Engine:** `FindIt.Indexing` implemented with iterative BFS discovery, `ExclusionPolicy` (hidden/system/reparse-point cycle guard/cloud-only placeholder detection), `BoundedChannel` (5000 capacity, 300-row SQLite batches), `WatcherCoordinator` (debounced create/modify/rename/delete + overflow recovery), and `IndexingOrchestrator` (pause/resume/cancel, restart recovery, 6h periodic reconciliation).
- [x] **5b. Real Phase 2 UI Wiring:** Connected Home, Indexed Locations, Indexed Files (virtualized + sortable + filterable), and Indexing Activity screens to real SQLite data via `BridgeRouter`.
- [x] **6. Search Engine:** `FindIt.Search` implemented with `SearchQueryParser`, `FuzzyMatcher`, `< 3` char fallback, 7-tier ranker, `queryId` cancellation, and snippet builder.
- [x] **7. Content Extraction & FTS5:** `FindIt.Extraction` (`TextCodeExtractor`, `PdfExtractor`, `OfficeOpenXmlExtractor`) + SQLite v2 FTS5 (`unicode61` + `trigram` + triggers) + `ContentExtractionWorker` implemented and tested.
- [x] **8. Floating Search & Previews:** Live `FloatingSearchApp`, visual filters, Compact & Expanded Previews, match navigation, shell actions (`fileId`-only), Favorites, and Recent Searches implemented.
- [x] **9. Management App & Onboarding:** 7-step Onboarding Wizard, Home, Indexed Locations, Indexed Files, Indexing Activity, Favorites, Recent Searches, complete Settings (General/Appearance/Search/Indexing/Shortcuts/Privacy/Diagnostics), and About implemented.
- [x] **10. Verification & Release:** Full regression suite (`15/15` tests), Phase 7 optimization benchmarks, NuGet + npm security audits (`0` vulnerabilities), `app.ico`, Velopack installer (`FindIt-win-Setup.exe`), Portable ZIP, `README.md`, `LICENSE`, `CHANGELOG.md`, and `.github/` OSS templates completed.
