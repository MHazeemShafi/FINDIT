# FindIt — Technical Architecture & Option Comparison

> **Target Runtime:** .NET 10 LTS (`net10.0-windows`, released Nov 11, 2025, supported through Nov 14, 2028)  
> **Primary Platform:** Windows 11 (Windows 10 compatibility evaluated separately)  
> **Approved Architecture:** **Option A — React + TypeScript + Vite hosted in Evergreen WebView2 with a native WPF + C#/.NET 10 LTS backend**, gated by a mandatory Phase 1 technical proof-of-concept (PoC).

---

## 1. Candidate Architectures

### Option A: React + WebView2 + .NET 10 LTS (WPF Host Shell)
- **Native Host (`FindIt.Desktop`):** .NET 10 WPF shell managing two native windows (`FloatingSearchWindow` and `MainWindow`), global hotkey (`RegisterHotKey`), active-monitor/DPI placement, system tray, Windows startup, single-instance named pipe, and hosting `Microsoft.Web.WebView2.Wpf`.
- **Core Backend (`FindIt.Core`, `FindIt.Indexing`, `FindIt.Search`, `FindIt.Storage`, `FindIt.Extraction`):** Pure .NET 10 libraries running in-process on background `Channel<T>` workers, using `Microsoft.Data.Sqlite` + FTS5.
- **UI (`FindIt.UI`):** React 19 + TypeScript + Vite + Tailwind CSS + `motion` + `lucide-react` + Radix UI + `@tanstack/react-virtual`, loaded from a local virtual host (`https://app.findit.local/`) with zero external network access.

### Option B: Pure Native WPF + C#/.NET 10 LTS
- **UI & Host:** XAML views, custom `ControlTemplate`s, `WindowChrome`, `DwmSetWindowAttribute` Acrylic/Mica, community libraries (e.g., WPF-UI), and MVVM (`CommunityToolkit.Mvvm`).
- **Core Backend:** Identical .NET 10 indexing, extraction, and SQLite FTS5 engine.

---

## 2. Detailed Evaluation Matrix

| Criterion | Option A: React + WebView2 + .NET 10 | Option B: Native WPF + .NET 10 |
|---|---|---|
| **Cold startup time** | Slower than pure WPF (~400–800 ms extra for WebView2 runtime init); mitigated by initializing WebView2 hidden at startup/tray. *Requires Phase 1 PoC measurement.* | Fast (~150–350 ms). |
| **Warm show/hide time** | Fast if floating window & WebView2 stay pre-warmed and hidden (`Visibility.Hidden` / `ShowWindow`), targeting `<250 ms`. | Very fast (`<50–100 ms`). |
| **Memory footprint (idle)** | Higher (~80–160 MB due to Chromium renderer + GPU process). | Lower (~35–70 MB). |
| **Memory during search** | ~100–200 MB (bounded by virtualized DOM). | ~45–90 MB. |
| **CPU usage idle / indexing** | Identical backend CPU; UI idle ~0% when hidden. | Identical backend CPU. |
| **UI responsiveness** | 60fps CSS/GPU transforms; backend runs off-thread. | 60fps DirectX; backend runs off-thread. |
| **Transparent window & Acrylic blur** | **Feasible with care:** Requires `DwmSetWindowAttribute` (`DWMSBT_TRANSIENTWINDOW`) on the native WPF/Win32 host + `DefaultBackgroundColor = Transparent` + transparent CSS root. Standard `WebView2` (`HwndHost`) cannot use `AllowsTransparency="True"`; `WebView2CompositionControl` or DWM-extended borderless window avoids airspace bugs. *Must be verified in Phase 1 PoC.* | Native `WindowChrome` + `DwmSetWindowAttribute` Acrylic works cleanly without Chromium compositor overhead. |
| **Global shortcut & active monitor** | Identical (handled by .NET Win32 layer). | Identical (handled by .NET Win32 layer). |
| **Multi-monitor & mixed-DPI** | Good when PerMonitorV2 DPI awareness is enabled in `app.manifest`; WebView2 handles CSS pixel scaling automatically. | Good with PerMonitorV2, though custom XAML bitmap/shadow scaling requires manual care. |
| **Tray & Startup with Windows** | Identical (.NET `H.NotifyIcon.Wpf` + Registry `Run` key). | Identical. |
| **Native filesystem access** | Identical (.NET backend); UI has zero direct FS access. | Identical. |
| **Frontend/backend bridge** | Requires typed JSON message contract over `PostWebMessageAsJson` + cancellation IDs. | Direct in-process C# method/event calls (simpler). |
| **Security boundaries** | Requires strict WebView2 hardening (virtual host mapping, CSP, disabled DevTools/navigation, allowlisted bridge commands). | No web engine attack surface; preview HTML/Markdown still needs safe rendering. |
| **Packaging & Installer** | Evergreen WebView2 Runtime is pre-installed on Windows 11 and most Windows 10 PCs; Velopack handles app + bootstrapper check. | No browser runtime dependency; slightly smaller installer. |
| **Automated UI testing** | Playwright / WebView2 CDP for React UI + xUnit for .NET backend. | FlaUI / WinAppDriver (more brittle) + xUnit. |
| **Accessibility** | Excellent web ARIA (`listbox`, `activedescendant`, `live` regions) exposed via Chromium UIA tree. | Native Windows UIA, requires verbose XAML `AutomationProperties`. |
| **React preference alignment** | **100% aligned** with locked user preference for modern React UI & effects. | **Does not satisfy** user's React preference. |

---

## 3. Approved Architecture & Mandatory Phase 1 PoC Gate

**Approved Option A (React + TypeScript + Vite + Evergreen WebView2 + WPF + .NET 10 LTS)** because:
1. It honors the requirement for modern React components and a transparent Spotlight-inspired UI while keeping all indexing, extraction, and SQLite FTS5 search in native **.NET 10 LTS**.
2. Pre-warming the hidden `FloatingSearchWindow` WebView2 instance eliminates Chromium cold-start latency when `Alt + Space` is pressed.
3. **Mandatory Phase 1 PoC Gate (Before Full App Implementation):** Rather than assuming WebView2 + WPF + Windows 11 Acrylic APIs compose cleanly, Phase 1 **must** first deliver and verify a minimal technical PoC validating:
   - Transparent WebView2 inside WPF (`DefaultBackgroundColor = Transparent` + transparent CSS root).
   - Native Windows 11 Acrylic backdrop (`DwmSetWindowAttribute` `DWMSBT_TRANSIENTWINDOW`).
   - Zero white or rectangular background artifacts, clean rounded corners, and proper clipping.
   - Mouse interaction and keyboard focus.
   - `Alt + Space` global shortcut, active-monitor positioning, multiple monitors, and mixed DPI (`PerMonitorV2`).
   - Reliable show/hide behavior with warm opening and focus **below 250 ms**.

---

## 4. Proposed Repository Structure

```text
findit/
├── docs/findit-planning/          # Approved planning blueprint
├── src/
│   ├── FindIt.Core/               # Domain models, settings, query parser, contracts
│   ├── FindIt.Storage/            # SQLite connection factory, migrations, FTS5 repositories
│   ├── FindIt.Indexing/           # Discovery, FileSystemWatcher, reconciliation, queues
│   ├── FindIt.Extraction/         # TXT/MD/Code, PdfPig, OpenXML adapters + limits
│   ├── FindIt.Search/             # Query planner, FTS5 + fuzzy matcher, ranker, snippets
│   ├── FindIt.Windows/            # Hotkeys, monitor/DPI, DWM Acrylic, tray, startup, shell
│   ├── FindIt.Desktop/            # WPF + WebView2 host, DI composition root, bridge router
│   └── FindIt.UI/                 # React + TypeScript + Vite + Tailwind frontend
├── tests/
│   ├── FindIt.Core.Tests/
│   ├── FindIt.Storage.Tests/
│   ├── FindIt.Indexing.Tests/
│   ├── FindIt.Extraction.Tests/
│   ├── FindIt.Search.Tests/
│   └── FindIt.UI.Tests/           # Vitest + Testing Library + Playwright
└── FindIt.sln
```
