# FindIt — Design System Specification

> **Design Philosophy:** Calm, precise, compact, unobtrusive desktop utility. High legibility over decorative excess.

---

## 1. Color Tokens

All UI surfaces reference semantic CSS custom properties (`--color-*`) mapped to Dark and Light themes. System theme (default) tracks Windows `AppsUseLightTheme` / `prefers-color-scheme`.

### 1.1 Base & Semantic Token Table

| Token | Dark Theme | Light Theme | Usage |
|---|---|---|---|
| `--bg-main` | `#111318` | `#F5F6F8` | Full-app main canvas |
| `--bg-surface` | `#191C23` | `#FFFFFF` | Cards, panels, sidebar, list containers |
| `--bg-elevated` | `#242833` | `#E9ECF2` | Popovers, context menus, active pills |
| `--bg-glass` | `rgba(25, 28, 35, 0.72)` | `rgba(255, 255, 255, 0.78)` | Floating search window overlay over native Acrylic |
| `--bg-glass-fallback` | `rgba(25, 28, 35, 0.94)` | `rgba(255, 255, 255, 0.95)` | Fallback when native backdrop blur is unavailable |
| `--bg-scrim` | `rgba(9, 11, 15, 0.56)` | `rgba(17, 19, 24, 0.32)` | Modal backdrop scrim |
| `--bg-skeleton` | `#242833` | `#E2E6EE` | Loading skeleton base |
| `--accent-primary` | `#3985FF` | `#246BDB` | Primary actions, active focus, active selection bar |
| `--accent-hover` | `#5296FF` | `#1D5AC0` | Hover state for primary buttons |
| `--accent-subtle` | `rgba(57, 133, 255, 0.16)` | `rgba(36, 107, 219, 0.12)` | Selected row tint, active nav item, filter chip active |
| `--text-primary` | `#F2F4F8` | `#111318` | Headings, filenames, primary body |
| `--text-secondary` | `#969EAC` | `#525A69` | Paths, metadata, secondary descriptions |
| `--text-tertiary` | `#6B7382` | `#747D8C` | Placeholders, keyboard hint labels |
| `--text-disabled` | `#4E5563` | `#A0A7B4` | Disabled controls and text |
| `--border-subtle` | `rgba(255, 255, 255, 0.08)` | `rgba(17, 19, 24, 0.08)` | Dividers, card outlines |
| `--border-glass` | `rgba(255, 255, 255, 0.14)` | `rgba(17, 19, 24, 0.12)` | Floating window 1px inner hairline border |
| `--border-focus` | `#5296FF` | `#246BDB` | Keyboard `:focus-visible` ring (2px) |
| `--state-hover` | `rgba(255, 255, 255, 0.05)` | `rgba(17, 19, 24, 0.04)` | Row and button hover |
| `--state-pressed` | `rgba(255, 255, 255, 0.09)` | `rgba(17, 19, 24, 0.08)` | Active press state |
| `--status-success` | `#35B77A` | `#1E8E5A` | Indexed complete, healthy status |
| `--status-warning` | `#E5A54B` | `#B87514` | Paused, partial index, skipped/locked warning |
| `--status-error` | `#F06464` | `#D13438` | Extraction failed, permission denied, hotkey conflict |
| `--status-info` | `#3985FF` | `#246BDB` | Active indexing, informational banner |
| `--highlight-bg` | `rgba(57, 133, 255, 0.28)` | `rgba(36, 107, 219, 0.18)` | Matched query term highlight background |
| `--highlight-text` | `#FFFFFF` | `#0F2D66` | Matched query term highlight text |
| `--badge-exact-bg` | `rgba(53, 183, 122, 0.16)` | `rgba(30, 142, 90, 0.12)` | Exact filename match badge |
| `--badge-content-bg` | `rgba(57, 133, 255, 0.16)` | `rgba(36, 107, 219, 0.12)` | Content match badge |

Contrast target: All primary text meets WCAG AA (>= 4.5:1); secondary text meets >= 4.5:1 on solid surfaces and >= 4.5:1 over the minimum-opacity glass tint.

---

## 2. Typography

- **Font Stack:** `'Segoe UI Variable Text', 'Segoe UI', system-ui, -apple-system, sans-serif`
- **Monospace Stack (paths, code snippets, shortcuts):** `'Cascadia Mono', 'Consolas', monospace`

| Role | Size | Weight | Line Height | Notes |
|---|---|---|---|---|
| Floating Search Input | `24px` (range 23–26px) | `400` | `1.3` | Single-line, horizontal scroll on overflow |
| Main Screen Heading | `22px` (range 20–24px) | `600` | `1.25` | Page titles (Home, Locations, Settings) |
| Section Heading | `16px` | `600` | `1.35` | Card/group headers |
| Result Filename | `14.5px` (range 14–15px) | `500` | `1.35` | Middle- or end-truncated with full tooltip |
| Body / Settings Label | `14px` | `400` | `1.45` | Standard UI copy |
| Metadata / Path / Snippet | `12.5px` (range 12–13px) | `400` | `1.4` | `text-overflow: ellipsis` for long paths |
| Keyboard Hint / Badge | `11.5px` (range 11–12px) | `500` | `1.2` | Never below `11px` to preserve readability at 100–200% DPI |

---

## 3. Dimensions, Spacing, and Geometry

- **Spacing Scale:** Multiples of `4px` / `8px` (`4, 8, 12, 16, 24, 32, 48`).
- **Floating Search Window:**
  - Default Width: `700px` (compact, no preview); `920px` when Compact Preview side-pane is open on screens >= `1100px` wide (on narrower displays, Compact Preview docks below the input or inside a split drawer to avoid horizontal overflow).
  - Minimum Width: `560px`; Maximum Width: `1040px` (with Expanded Preview).
  - Search Field Height: `64px` (range 60–68px).
  - Result Row Height: `68px` (range 64–76px; `56px` when no snippet is shown).
  - Max Floating Window Height: `min(620px, 78vh)` of the active monitor's work area.
  - Corner Radius: `18px` (range 16–20px) for the floating window; `10px` for result rows/cards; `6px` for badges/keycaps.
  - Safe Screen Margin: `24px` minimum from taskbar/monitor edges.

---

## 4. Glass, Transparency, and Motion

### 4.1 Glass & Backdrop Strategy
- **Floating Search Window Only:** Native Windows 11 Acrylic (`DwmSetWindowAttribute` with `DWMSBT_TRANSIENTWINDOW`) combined with `WebView2` `DefaultBackgroundColor = Transparent` and a high-legibility React tint layer (`--bg-glass`).
- **Full Desktop Application:** Uses solid/standard `--bg-main` and `--bg-surface` (optionally Mica on titlebar) so long-form tables and settings remain effortless to read.
- **Readability Guard:** `--bg-glass` uses >= 72% opacity in Dark mode and >= 78% opacity in Light mode so high-contrast desktop wallpapers never wash out result text.

### 4.2 Motion System
- **Standard Duration:** `150ms` (within 120–180ms target), `cubic-bezier(0.2, 0.0, 0.0, 1.0)`.
- **Animated Interactions:**
  - Floating window entrance/exit (subtle scale `0.98 -> 1.0` + opacity `0 -> 1`, `140ms`).
  - Result list height expansion/collapse.
  - Selection highlight movement.
  - Preview pane open/close (`160ms`).
  - Sidebar collapse/expand and hover/pressed feedback.
- **Strict Rules:** Never delay keystrokes or search dispatch for animations; respect `prefers-reduced-motion: reduce` and FindIt's explicit *Reduced Motion* setting (collapses transitions to `0ms` instant state changes).

---

## 5. Iconography & File-Type Visuals

- **UI Icons:** `lucide-react` (ISC license), `16px`–`20px` stroke icons (`1.75px` stroke width).
- **File Type Icons:** Deterministic SVG icon set mapped by verified file category + extension (Folder, PDF, Word, PowerPoint, Excel, Markdown/Text, Code, Image, Generic File), avoiding per-row shell icon extraction during rapid scrolling.
- **Thumbnails:** Opt-in/lazy thumbnail loading for supported image files only when visible in viewport or Compact/Expanded Preview, bounded by an LRU cache and never generated synchronously on scroll.

---

## 6. Design Component Inventory

Every shared component below is owned in `src/components/` with typed props, keyboard support, and ARIA semantics:

| Component | Purpose | Key Variants / States | Keyboard & Accessibility |
|---|---|---|---|
| `FloatingSearchWindow` | Root floating shell | `empty`, `results`, `compact-preview`, `expanded-preview`, `error` | `role="dialog"`, `aria-label="FindIt Quick Search"`, focus trap |
| `SearchInput` | Primary Spotlight query bar | `default`, `loading`, `with-filters` | Always focused on open; preserves `Ctrl+A/C/V`, Home/End, Left/Right |
| `SearchResultList` | Virtualized result container | `grouped`, `flat`, `empty`, `no-results` | `role="listbox"`, `aria-activedescendant` |
| `SearchResultRow` | Single file/folder result | `default`, `selected`, `hover`, `stale` | `role="option"`, `aria-selected`, double-click opens |
| `ResultGroup` | Optional category header | `Best Match`, `Files`, `Documents`, `Code` | Non-focusable section header (`role="presentation"`) |
| `FileTypeIcon` | Category/extension icon | `sm (16px)`, `md (24px)`, `lg (32px)` | Decorative `aria-hidden="true"` |
| `FileThumbnail` | Safe lazy image preview | `loading`, `loaded`, `fallback` | Alt text = filename |
| `MatchExplanation` | Truthful match badge | `exact-name`, `prefix-name`, `contains-name`, `phrase-content`, `content`, `metadata` | Color + icon + text label (never color-only) |
| `HighlightedSnippet` | Escaped text with `<mark>` spans | `single-line`, `multi-line` | Plain text escaping (never `dangerouslySetInnerHTML`) |
| `CompactPreview` | Default side/bottom preview | `text`, `metadata-only`, `loading`, `unsupported` | `Ctrl+P` toggles; "Expand" button |
| `ExpandedPreview` | Larger inspection pane | `text-navigable`, `unsupported`, `truncated` | Prev/Next match buttons, `Esc` closes |
| `PreviewToolbar` | Actions inside preview | `compact`, `expanded` | Open, Open Folder, Copy Path, Favorite, Expand/Collapse |
| `MatchNavigation` | Prev/Next match counter | `active (e.g. 2 of 7)`, `none` | `F3` / `Shift+F3` or button click |
| `FilterChip` | Visual active filter pill | `type`, `ext`, `in`, `modified`, `size`, `favorites` | Removable via Backspace or `X` button |
| `FilterPopover` | Visual filter builder | `closed`, `open` | Arrow navigation, `Esc` closes |
| `ContextMenu` | Result action menu | `file`, `folder`, `missing-file` | `Shift+F10` / right-click; Arrow/Enter/Esc |
| `KeyboardHint` | Footer keycap legend | `default`, `compact` | `aria-hidden` or concise screen-reader summary |
| `EmptyState` | Initial / no-results state | `initial`, `no-results`, `no-locations` | Actionable CTA button |
| `ErrorState` | Recoverable failure banner | `service-down`, `db-error`, `location-offline`, `missing-file` | `role="alert"` + recovery button |
| `LoadingState` | Subtle progress / skeleton | `spinner`, `skeleton-rows` | `aria-busy="true"` |
| `IndexingStatus` | Live indexer pill/bar | `idle`, `discovering`, `extracting`, `paused`, `error` | Live region `aria-live="polite"` |
| `ProgressIndicator` | Determinate/indeterminate bar | `determinate`, `indeterminate` | `role="progressbar"` with accurate `aria-valuenow` only when known |
| `Sidebar` | Full-app navigation rail | `expanded`, `collapsed` | `nav` landmark, arrow/tab navigation |
| `NavigationItem` | Sidebar route link | `default`, `active`, `badge` | `aria-current="page"` |
| `SettingsRow` | Label + description + control | `toggle`, `select`, `hotkey`, `action` | Associated `<label>` and `aria-describedby` |
| `ThemeSelector` | System / Dark / Light picker | `system`, `dark`, `light` | `role="radiogroup"` |
| `FolderPickerRow` | Onboarding/Locations folder row | `selected`, `unselected`, `inaccessible` | Checkbox + path tooltip |
| `IndexedLocationCard` | Location status & controls | `healthy`, `scanning`, `paused`, `offline`, `error` | Pause, Rescan, Exclude, Remove actions |
| `IndexedFileTable` | Virtualized sortable table | `loading`, `populated`, `empty` | Column sort `aria-sort`, row context menu |
| `ActivityEventRow` | Error/activity log item | `info`, `warning`, `error` | Expandable safe detail |
| `ConfirmationDialog` | Destructive/consent modal | `remove-location`, `reset-index`, `full-drive-consent` | Focus trap, `Esc` cancels |
| `Toast` | Transient feedback | `success`, `info`, `warning`, `error` | `role="status"`, auto-dismiss (pauses on hover) |
| `Tooltip` | Icon-only button label | `top`, `bottom`, `right` | Triggered on hover AND keyboard focus |
