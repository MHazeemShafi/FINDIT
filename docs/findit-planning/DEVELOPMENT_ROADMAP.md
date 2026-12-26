# FindIt — Phased Development Roadmap

> **Execution Rule:** No phase begins until the Phase 0 blueprint is explicitly approved. Work is ordered by dependency and technical risk, without fabricated delivery dates.

---

## Phase 0 — Product & Engineering Preparation (Current Phase)
- **Deliverables:** All 18 planning documents in `docs/findit-planning/`.
- **Exit Condition:** User reviews and approves the architecture, open decisions, and roadmap.

## Phase 1A — Mandatory Technical Proof-of-Concept (PoC)
- **Objectives:** Test the actual WPF + WebView2 + Windows 11 Acrylic + Win32 hotkey/DPI combination before building the full application.
- **Work Items:**
  - Minimal WPF borderless window hosting Evergreen `WebView2` (`DefaultBackgroundColor = Transparent`) + transparent React/Vite root.
  - Native Windows 11 Acrylic backdrop (`DwmSetWindowAttribute` `DWMSBT_TRANSIENTWINDOW`) + rounded corners (`DWMWCP_ROUND`) + clean clipping.
  - Verify zero white/rectangular background artifacts during show, resize, and hide.
  - `Alt + Space` global shortcut (`RegisterHotKey`), active-monitor work-area positioning, multi-monitor & mixed-DPI (`PerMonitorV2`) placement.
  - Reliable show/hide lifecycle, mouse interaction, and immediate `SearchInput` keyboard focus.
  - Measure warm open-and-focus latency across repeated show/hide cycles.
- **Exit Criteria:** All PoC checks pass on Windows 11, and warm open-and-focus latency is **< 250 ms**.

## Phase 1B — Desktop Shell & Visual Foundation
- **Objectives:** Build the production desktop host and UI shell after Phase 1A PoC sign-off.
- **Work Items:** Full solution scaffolding (`FindIt.sln`), `FloatingSearchWindow` + `MainWindow`, `H.NotifyIcon.Wpf` tray, Windows startup registry (`Run` key), single-instance mutex/named pipe, hardened typed WebView2 bridge (`v1` envelope), React design tokens, and System/Dark/Light theme sync.
- **Exit Criteria:** Bridge security checks pass; tray, startup, and single-instance behavior verified.

## Phase 2 — Filesystem Discovery & Metadata Indexing (Completed)
- **Objectives:** Reliable traversal, exclusions, SQLite WAL persistence, and incremental monitoring.
- **Delivered:** `FindIt.Storage` (SQLite WAL + migrations + corruption recovery), `FindIt.Indexing` (iterative discovery, reparse-point guard, `FileSystemWatcher` + debouncer + reconciliation, pause/resume/cancel, restart recovery), real Home/Locations/Files/Activity UI wiring, and `FindIt.Indexing.Tests` fixture suite. (FTS5 tables and content extraction remain scoped for Phases 3–4.)

## Phase 3 — Filename & Metadata Search
- **Objectives:** Sub-200ms filename, fuzzy, and metadata search with cancellation.
- **Work Items:** Query parser, `files_name_fts` trigram + bounded Damerau-Levenshtein fuzzy matcher, deterministic ranker, `queryId` cancellation, virtualized `SearchResultList`, keyboard navigation, `Esc` precedence.
- **Exit Criteria:** Rapid typing never shows stale results; all keyboard shortcuts and editing keys work.

## Phase 4 — Full-Text Indexing & Content Extraction
- **Objectives:** Safe read-only content extraction into FTS5 `unicode61`.
- **Work Items:** Streaming TXT/MD/Web/Code reader, `PdfPig` adapter, `DocumentFormat.OpenXml` (DOCX/PPTX/XLSX) adapters, resource caps & timeouts, `file_content_fts` sync, snippet segment builder, truthful `MatchExplanation`.
- **Exit Criteria:** Encrypted/corrupt/huge files fail safely without stopping the indexer; snippets accurately highlight matches.

## Phase 5 — Complete Search Experience & Previews
- **Objectives:** Compact & Expanded Preview, actions, filters, Favorites, Recent Searches.
- **Work Items:** `CompactPreview`, `ExpandedPreview`, `MatchNavigation` (`F3`/`Shift+F3`), `FilterChip`/`FilterPopover` sync, `ContextMenu`, shell open/folder/copy/properties, Favorites & Recent Searches.
- **Exit Criteria:** Both preview modes work smoothly; HTML/SVG previews execute zero scripts.

## Phase 6 — Full Management Application & Onboarding
- **Objectives:** All management screens and the 6-step first-run onboarding wizard.
- **Work Items:** Home, Indexed Locations (including opt-in full-drive consent), Indexed Files virtualized table, Indexing Activity, Settings (all sections), About, 6-step Onboarding.
- **Exit Criteria:** End-to-end onboarding → indexing → search → settings flow verified.

## Phase 7 — Reliability, Performance & Accessibility Hardening
- **Objectives:** Profile against reference datasets, fix bottlenecks, audit security & accessibility.
- **Work Items:** Benchmark p50/p95 on 250k dataset, memory/CPU tuning, multi-monitor/DPI/sleep-resume matrix, `axe-core` & NVDA/Narrator screen-reader pass, WebView2 security audit.
- **Exit Criteria:** All acceptance tests in `TESTING_STRATEGY.md` pass.

## Phase 8 — Public Release Preparation
- **Objectives:** Packaging, documentation, and open-source release readiness.
- **Work Items:** Velopack user-level installer (`Setup.exe`) + Evergreen WebView2 check, OSS license & third-party notices, README, privacy/security docs, GitHub release workflow, code-signing decision (see `OPEN_DECISIONS.md`).
- **Exit Criteria:** Clean install, update, and uninstall (with startup registry cleanup) verified on clean Windows 10/11 VMs.
