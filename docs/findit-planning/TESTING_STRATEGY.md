# FindIt — Testing Strategy & Acceptance Criteria

---

## 1. Test Pyramid & Tooling

- **Unit Tests (`xUnit` for .NET, `Vitest` for React):** Query parser, ranker, FTS5 query sanitizer, path canonicalization, exclusion glob matching, snippet segmenter, bridge schema validation, React state & keyboard precedence.
- **Integration Tests (`xUnit` + temp directories + real SQLite):** Discovery traversal, `FileSystemWatcher` + reconciliation, PdfPig/OpenXML/Text extraction on real sample fixtures (including corrupt/encrypted/empty files), FTS5 trigger sync, overlapping roots removal.
- **UI & E2E Tests (`Playwright` against Vite/WebView2):** Keyboard navigation, `Esc` precedence, Compact/Expanded preview toggle, theme switching, onboarding flow, accessibility (`axe-core`).
- **System / Windows Integration Tests (Manual + scripted checklist):** `Alt + Space` hotkey conflict, multi-monitor mixed-DPI placement, tray/startup registry, single-instance pipe, sleep/resume, display unplug.

---

## 2. Core Test Matrix

- **Filesystem:** Empty folder, 100k+ file tree, overlapping roots, ACL permission denied, hidden/system files, paths >260 chars, Unicode/emoji filenames, symlinks/junctions (no infinite loop), USB drive disconnect/reconnect, locked file retry, directory rename.
- **Indexing:** First scan, incremental watcher update, pause/resume, cancel, app kill mid-scan & recovery, watcher buffer overflow → reconciliation, corrupt DB → rebuild prompt.
- **Extraction:** Valid/empty/huge/encrypted/corrupt PDF, DOCX, PPTX, XLSX, UTF-8/Windows-1252 text, binary disguised as `.txt`.
- **Search:** Exact/prefix/fuzzy filename, phrase in content, truthful match badge, invalid filter syntax, search while indexing, rapid typing cancellation, stale/deleted file handling.

---

### Phase 1 Technical PoC Acceptance Criteria (Mandatory Gate)
- **Visual & Composition:** Transparent WebView2 inside WPF renders Windows 11 Acrylic (`DWMSBT_TRANSIENTWINDOW`) with rounded corners, proper clipping, and **zero** white or rectangular artifacts on show, resize, or hide.
- **Input & Focus:** Mouse clicks, hover states, and immediate `SearchInput` keyboard focus work reliably on every open.
- **Windows Integration:** `Alt + Space` global shortcut toggles visibility; window centers on the active monitor's work area across multiple monitors with mixed DPI (`PerMonitorV2`, e.g., 100% + 125%/150%).
- **Latency:** Warm open + input focus completes in **< 250 ms** (measured over 20 consecutive show/hide cycles).

### Representative Feature Acceptance Criteria

| Feature | Preconditions | User Action | Expected Observable Result | Failure Cases | Performance / Quality |
|---|---|---|---|---|---|
| **Global Quick Search** | FindIt running in tray; `Alt+Space` registered | Press `Alt+Space` | Floating window appears on active monitor, focused in `SearchInput` | If hotkey conflicted, Settings/Tray warns and offers rebind | Visible & focused `< 250 ms` (target) |
| **Live Hybrid Search** | >= 1 location indexed | Type `type:pdf normalization` | Results list PDFs matching filename or content with `<mark>` highlights and accurate `MatchExplanation` | Invalid filter shows non-blocking hint; stale query responses discarded | `< 200 ms` p95 (target) |
| **Compact & Expanded Preview** | Result selected | Press `Ctrl+P`, then click Expand (`Ctrl+Shift+P`) | Compact Preview opens; Expand shows extended text + match navigation (`1 of N`) | Unsupported/encrypted file shows metadata + reason + Open Original | Zero UI freeze; no script execution |
| **First-Run Startup Choice** | Fresh install at Step 4 | Select Option A (Start with Windows & tray) or B (Manual only) | Registry `Run` key and tray behavior match selection; reversible in Settings | Registry write error surfaced clearly | Accessible via keyboard & screen reader |
