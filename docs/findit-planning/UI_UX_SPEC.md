# FindIt — UI/UX Specification

---

## 1. Floating Quick Search (Primary Experience)

### 1.1 Global Launch & Window Lifecycle
- **Shortcut:** `Alt + Space` (default, configurable).
- **Positioning:** Detects active monitor (monitor containing foreground window or cursor), centers horizontally in the active monitor's work area, and positions ~18% from the top edge, respecting taskbar and `24px` safe margins.
- **Focus:** Focuses `SearchInput` immediately on show.
- **Query Persistence Policy (Approved):** Keep the previous floating search query **in memory only for 5 minutes** (pre-selecting the text on reopen so typing immediately replaces it while allowing quick resume). Clear the in-memory query immediately when FindIt exits. **Recent Searches** (persisted in SQLite) remains a completely separate feature.
- **Hotkey Conflict:** If `RegisterHotKey` fails, FindIt never claims the shortcut is active; it surfaces a persistent warning in the tray tooltip, Home screen, and Settings → Shortcuts with a one-click rebind flow.

### 1.2 States of the Floating Window
1. **Initial Empty State:**
   - FindIt icon + `SearchInput` ("Search files, documents, and code...").
   - Compact filter trigger button + subtle `IndexingStatus` pill (if active).
   - Recent searches list (max 5 items, keyboard-selectable) when available; otherwise concise filter hints (`type:pdf`, `in:Downloads`, `modified:7d`).
   - Footer `KeyboardHint` bar: `↑↓ Navigate`, `↵ Open`, `Ctrl+P Preview`, `Esc Close`.
2. **Live Typing & Results State:**
   - Shows up to 50 ranked results (virtualized).
   - First result is auto-selected when results appear; if the user manually moved selection and a newer response arrives, preserve selection by `fileId` if still present, otherwise reset to index `0`.
   - Window height expands smoothly (`150ms`) up to `min(620px, 78vh)`.
3. **No Results State:**
   - States clearly: *"No matching indexed items found."*
   - Offers contextual suggestions: clear active filters, check Indexed Locations, or note if indexing is still in progress. Never implies unindexed drives were searched.
4. **Error State:**
   - Distinguishes: Search service unavailable, Database unavailable/corrupt, Indexed location inaccessible, File no longer exists (stale entry with "Remove from index" / "Rescan" option).

### 1.3 Result Row Layout
Each `SearchResultRow` displays (in visual priority order):
1. `FileTypeIcon` (or lazy `FileThumbnail` for images).
2. **Filename** with `<mark>` highlighted query terms.
3. **Parent folder / concise path** (truncated middle/end, full path on hover tooltip).
4. **MatchExplanation badge + single-line `HighlightedSnippet`** (when content/metadata matched).
5. **Secondary metadata** (file type/extension + relative modified date) right-aligned.

### 1.4 Keyboard Interaction & Precedence
- `Up` / `Down`: Move result selection (wraps or stops at bounds; does not move cursor out of single-line input).
- `Enter`: Open selected file using OS default handler.
- `Shift + Enter` (canonical): Open containing folder in File Explorer and select the file (`/select,"<path>"`). (`Ctrl + Enter` is not bound separately to avoid conflict/confusion.)
- `Ctrl + Shift + C`: Copy full path to clipboard + show subtle Toast.
- `Ctrl + P`: Toggle Preview (opens Compact Preview by default; if Compact is open, toggles Expanded Preview or closes based on preview toggle button—specifically: `Ctrl+P` toggles preview pane visibility, and `Ctrl+Shift+P` or the Expand button switches between Compact and Expanded).
- `Ctrl + K`: Focus `SearchInput` and select all text.
- `Tab`: Move between `SearchInput`, filter chips/button, and preview toolbar actions.
- `Esc` **Exact Precedence:**
  1. If a ContextMenu or FilterPopover is open → close it.
  2. Else if Expanded Preview is open → return to Compact Preview (or close preview).
  3. Else if `SearchInput` is non-empty → clear query and return to Initial Empty State.
  4. Else → hide the floating window.
- **Preserved Standard Editing Shortcuts:** `Ctrl+A`, `Ctrl+C`, `Ctrl+V`, `Ctrl+X`, `Ctrl+Z`, `Left`/`Right`, `Home`/`End` work normally inside `SearchInput`.

---

## 2. Preview System (Compact & Expanded)

### 2.1 Compact Preview (Default)
- Appears alongside the result list (right pane when width permits, or bottom drawer on narrow screens).
- Displays: Filename, full/copyable location, `MatchExplanation`, matching snippet with highlighted terms, basic properties (type, size, modified date, indexing status), and **Expand (`Ctrl+Shift+P`)** + **Open** buttons.

### 2.2 Expanded Preview
- Expands the preview pane (or opens a larger split view) showing:
  - Extended extracted document text (up to safe preview cap, e.g., 100 KB per view with "truncated" notice if larger).
  - Highlighted matches with `MatchNavigation` (Previous / Next match, `e.g. 2 of 9`).
  - Full file properties (created, modified, size, MIME/type, content index state).
  - Toolbar: Open Original, Open Folder, Copy Path, Favorite toggle, Collapse to Compact.
- **Unsupported / Binary / Image Formats:** Shows file type, metadata, image thumbnail (for supported images), clear reason why text preview is unavailable, and an **Open Original** button. Never executes scripts, macros, or active HTML.

---

## 3. Full Desktop Application

Uses the same design tokens and shared React components, with a persistent left `Sidebar`:
- **Search:** Quick Search (launches/focuses floating or embedded search), Recent Searches, Favorites.
- **Library:** Indexed Locations, Indexed Files, Indexing Activity.
- **Application:** Settings, About FindIt.

### 3.1 Screen Specifications
- **Home:** Shows real metrics (Total Indexed Files, Indexed Locations count, Current Indexing Status, Last Successful Scan), Recent Searches, Recently Modified Indexed Files, and a Quick Search CTA. No fabricated charts.
- **Indexed Locations:** Add folder, Remove folder (removes index records for that location without touching disk files; overlapping roots keep shared records; Favorites/Recent Searches pointing to removed paths are marked unavailable or cleaned per user-clearable history), Optional Full-Drive opt-in, Subfolder exclusions, Pause/Resume per location, Rescan, file count, last scan time, and permission/offline badges.
- **Indexed Files:** Virtualized, sortable table (`Name`, `Type/Ext`, `Location`, `Size`, `Modified`, `Content Status`). Supports Open, Open Folder, Copy Path, and stale-file reconciliation indicator.
- **Indexing Activity:** Overall state, current location, discovered count, processed count, extracted document count, skipped count, error count, indeterminate progress bar during discovery (determinate only when discovery count is known), Pause/Resume/Cancel, and recent error log with safe explanations.
- **Settings:** Organized into General, Appearance (System/Dark/Light, Reduced Motion), Search (result limit, default preview mode, history controls), Indexing (background policy, resource mode, reconciliation interval, content extraction toggles), Locations & Exclusions, Shortcuts (hotkey recorder + conflict check + reset), Privacy (index path, clear history/favorites, rebuild index, opt-in diagnostics), Advanced (database path info, export sanitized diagnostic bundle, version).
- **About:** Version, open-source license, GitHub/Docs/Bug Report placeholders (until repo URL is set), third-party notices, update status.

---

## 4. First-Run Onboarding Flow

Linear 6-step wizard (skippable where optional, keyboard & screen-reader accessible, crash-resumable):
1. **Welcome:** Plain-language explanation of local indexing (filenames + supported contents, zero cloud upload).
2. **Choose Locations:** Checkboxes for `Documents`, `Downloads`, `Desktop`, `Pictures`, plus `Add Custom Folder`. Nothing preselected silently; no full drives preselected.
3. **Optional Full-Drive Indexing:** Explicitly opt-in. Explains CPU, disk space, and privacy implications; allows drive selection + exclusions.
4. **Startup Behavior (Locked Requirement):**
   - *Option A:* **Start with Windows and remain available in the system tray.** Open search anytime with the global shortcut.
   - *Option B:* **Only run when manually opened.** Do not automatically start with Windows.
5. **Global Shortcut:** Default `Alt + Space` with live test & conflict detection.
6. **Begin Indexing:** Starts discovery immediately; explains filename search becomes available before full-text extraction completes. "Finish & Start Searching" button lets the user use FindIt while indexing continues.
