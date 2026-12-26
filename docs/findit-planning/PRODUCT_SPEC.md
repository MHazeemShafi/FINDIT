# FindIt — Product Specification

> **Document Status:** Approved Decisions Recorded — Phase 1 PoC Pending Approval  
> **Target Platform:** Windows 11 (primary supported platform); Windows 10 compatibility evaluated separately  
> **Distribution Goal:** Free and Open-Source (MIT License)  

---

## 1. Product Identity & Vision

- **Product Name:** FindIt
- **Tagline:** *Find anything. Anywhere on your PC.*
- **Category:** Universal Local Computer Search Utility
- **Primary Purpose:** Fast, private, local-first search across files, filenames, metadata, and supported document/source-code contents on a user's Windows PC.

### 1.1 Problem Statement
Windows built-in search often feels slow, inconsistent, or cluttered with web results and OS settings. Power tools like Everything excel at filename-only NTFS MFT lookups but do not provide a modern Spotlight-style floating experience with full-text document search, match explanations, and compact/expanded previews out of the box. FindIt bridges this gap: **Spotlight-grade speed and visual calm**, combined with **deep local content search** over documents and code.

### 1.2 Representative User Needs
- *"Find the PDF where I wrote about database normalization."*
- *"Find the Java file containing a particular class or method name."*
- *"Find a presentation even though I only remember a phrase inside it."*
- *"Show me the image files in Downloads modified recently."*
- *"Find a spreadsheet that contains a customer or project name."*
- *"Open the folder containing this result."*

### 1.3 Target Users
1. **General Windows Users:** Searching Downloads, Documents, Desktop, and Pictures without learning query syntax.
2. **Students:** Searching lecture PDFs, Word notes, PowerPoint decks, and assignment code.
3. **Software Developers:** Searching source files, configs, and logs across project directories.
4. **Knowledge Workers / Professionals:** Searching reports, spreadsheets, and presentations.
5. **Power Users:** Leveraging operator syntax (`type:`, `ext:`, `in:`, `size:`, `modified:`, `content:`), keyboard-only navigation, and indexing controls.

---

## 2. Product Principles

1. **Local-first by design:** File contents, filenames, and paths are never uploaded.
2. **Zero account friction:** No registration, login, or cloud account required.
3. **Offline-capable:** No mandatory network connection for any core operation.
4. **No mandatory AI/cloud API:** Deterministic, transparent local indexing and ranking.
5. **Explicit user consent for locations:** User chooses which folders to index; full-drive indexing is strictly opt-in and clearly explained.
6. **Non-destructive:** Original files are opened read-only for indexing and preview; FindIt never modifies or deletes user files.
7. **Truthful match explanations:** Every result's match badge/snippet is derived from actual indexed fields. Filename-only matches are never labeled as content matches.
8. **Respectful background resource usage:** Indexing must not degrade normal PC responsiveness.
9. **Progressive utility:** Filename and metadata search work immediately as discovery runs, before full-text extraction completes.
10. **Visible, recoverable failures:** Permission errors, corrupt files, and hotkey conflicts are surfaced clearly with recovery actions.

---

## 3. What FindIt Is Not

FindIt is **not**:
- A disk space analyzer or storage cleaner.
- A duplicate file remover.
- A general-purpose file manager (replacement for File Explorer).
- A cloud drive or cross-device sync service.
- An AI chatbot or semantic RAG assistant.
- A system optimizer or registry cleaner.

---

## 4. Locked Product & UX Decisions

These decisions are fixed unless a genuine technical impossibility is discovered and approved by the user:

| # | Decision | Specification |
|---|---|---|
| 1 | Visual direction | Modern minimal, Spotlight-inspired |
| 2 | Primary interface | Floating Spotlight-style search window |
| 3 | Floating search appearance | Transparent / frosted-glass surface, restrained blur, fine borders, soft shadows, high text readability |
| 4 | Frontend preference | Modern React components + React UI effects (evaluated seriously against WPF in [ARCHITECTURE.md](ARCHITECTURE.md)) |
| 5 | Appearance themes | System default (default, follows Windows), Dark, Light |
| 6 | Preview modes | Both **Compact Preview** (default) and **Expanded Preview** |
| 7 | Startup behavior | Asked during first-run setup: (A) Start with Windows & stay in system tray, or (B) Run only when manually opened. Reversible in Settings |
| 8 | Global shortcut | `Alt + Space` default, user-configurable, with conflict detection |
| 9 | Indexing locations | User-selected folders; optional full-drive indexing (never silent) |
| 10 | Core search | Filename search, fuzzy matching, metadata filters, full-text search over supported documents/code |
| 11 | Privacy | Local-first, no content upload, no account, no telemetry containing filenames or content |
| 12 | Original files | Read-only access; no automatic modification or deletion |
| 13 | MVP exclusions | OCR, AI/embeddings, cloud sync, duplicate detection, automatic cleanup, mobile |
| 14 | Planning first | No application code until the blueprint is reviewed and approved |

---

## 5. MVP Scope vs. Explicitly Postponed

### 5.1 MVP Scope (In-Scope)
- Floating quick-search window with `Alt + Space` global hotkey and active-monitor positioning.
- First-run onboarding (locations, optional full-drive consent, startup/tray choice, shortcut test, initial scan).
- Full management desktop window (Home, Quick Search, Recent Searches, Favorites, Indexed Locations, Indexed Files, Indexing Activity, Settings, About).
- Filesystem discovery, exclusions, `FileSystemWatcher` incremental updates, and periodic reconciliation.
- Filename exact/prefix/substring/fuzzy search, metadata filtering, and SQLite FTS5 full-text search.
- Read-only content extraction for TXT, MD, PDF, DOCX, PPTX, XLSX, and supported web/code files; metadata-only for supported images.
- Truthful match explanations, snippet highlighting, Compact Preview, and Expanded Preview with match navigation.
- File actions: Open, Open Containing Folder, Copy Path, Preview, Show Properties, Add/Remove Favorite.
- System / Dark / Light themes, reduced-motion support, keyboard navigation, and accessibility baseline.
- Crash-safe SQLite WAL persistence, pause/resume indexing, and safe error reporting.

### 5.2 Explicitly Postponed (Out of Scope for MVP)
- OCR (text extraction from images or scanned PDFs).
- Visual / perceptual image search.
- AI natural-language search, local embeddings, vector databases, or cloud LLM integration.
- Duplicate file detection and related-file recommendations.
- File cleanup, bulk rename, or automatic deletion.
- Cloud sync, multi-device index sync, and mobile companion apps.
- Archive content indexing (`.zip`, `.7z`, `.tar`, `.rar`).
- Third-party plugin/extension ecosystem.

---

## 6. Cross-References
- Visual tokens & component specs: [DESIGN_SYSTEM.md](DESIGN_SYSTEM.md)
- All screens & interactions: [UI_UX_SPEC.md](UI_UX_SPEC.md)
- Architecture decision: [ARCHITECTURE.md](ARCHITECTURE.md)
- Open decisions requiring approval: [OPEN_DECISIONS.md](OPEN_DECISIONS.md)
