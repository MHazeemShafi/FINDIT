# FindIt

**Find anything. Anywhere on your PC.**

FindIt is a fast, local-first, open-source universal search application for Windows. It pairs a Spotlight-inspired floating search bar (native Windows 11 Acrylic + React) with a local SQLite FTS5 indexing and search engine—no accounts, no cloud uploads, and zero modifications to your original files.

---

## Features

- **Floating Quick Search (`Alt + Space`):** Transparent frosted-glass search bar positioned on your active monitor, pre-warmed for ~20–26 ms open-and-focus response.
- **Hybrid Filename & Full-Text Search:**
  - Exact, prefix, substring (`FTS5 trigram`), and typo-tolerant fuzzy filename matching.
  - Full-text content indexing (`FTS5 unicode61`) with exact phrase search (`"..."`), snippets, and `<mark>` highlights.
  - Optional operators (`type:`, `ext:`, `in:`, `size:`, `modified:`, `name:`, `content:`, `is:favorite`) plus visual quick filters.
- **Supported Formats:**
  - **Text & Code:** `.txt`, `.md`, `.html`/`.htm`, `.css`, `.js`, `.ts`, `.jsx`, `.tsx`, `.json`, `.xml`, `.py`, `.java`, `.c`, `.cpp`, `.cs`, `.sql`.
  - **Documents:** `.pdf` (PdfPig), `.docx`, `.pptx`, `.xlsx` (Open XML SDK).
  - **Images:** Filename and metadata indexing (`.png`, `.jpg`, `.jpeg`, `.webp`, `.gif`, `.svg`); OCR is postponed.
- **Compact & Expanded Previews:** Press `Ctrl + P` to toggle Compact Preview or `Ctrl + Shift + P` for Expanded Preview with match navigation. All previews render as safe plain text—never executing scripts or macros.
- **Local-First Privacy:** Everything stays in `%LocalAppData%\FindIt\` (or `./Data/` in Portable mode). Original files are accessed read-only.

---

## System Requirements

- **Primary Platform:** Windows 11 (21H2+ / 22H2+ / 24H2+); Windows 10 compatibility is evaluated separately.
- **.NET Runtime:** .NET 10 Desktop Runtime (`Microsoft.WindowsDesktop.App 10.0.x`).
- **WebView2:** Microsoft Edge Evergreen WebView2 Runtime (pre-installed on Windows 11).

---

## Installation

### Standard Windows Installer
1. Download `FindIt-win-Setup.exe` from [GitHub Releases](https://github.com/MHazeemShafi/findit/releases).
2. Run `FindIt-win-Setup.exe` (installs per-user to `%LocalAppData%\FindIt` without requiring Administrator privileges).
3. Complete the 7-step First-Run Setup Wizard.

> **Note on Unsigned Releases:** Early alpha/beta builds (`0.5.0-beta.1`) are unsigned; Windows SmartScreen may show a prompt until code signing is configured for `v1.0.0`.

### Portable Edition
1. Extract `FindIt-0.5.0-beta.1-win-x64-portable.zip` to any folder.
2. Run `FindIt.exe` (`portable.flag` keeps settings and `index.db` inside `./Data/`).

### Uninstalling
- Uninstall via **Windows Settings → Apps → Installed Apps → FindIt**.
- Uninstalling removes the application and cleans up the `HKCU\...\Run\FindIt` startup entry while preserving your local index/settings in `%LocalAppData%\FindIt` unless you choose to remove them.

---

## Keyboard Shortcuts

| Shortcut | Action |
|---|---|
| `Alt + Space` | Toggle Floating Quick Search (configurable) |
| `↑` / `↓` | Navigate search results |
| `Enter` | Open selected file |
| `Shift + Enter` | Open containing folder in File Explorer |
| `Ctrl + Shift + C` | Copy full path |
| `Ctrl + P` | Toggle Compact Preview |
| `Ctrl + Shift + P` | Toggle Expanded Preview |
| `Ctrl + K` | Focus search input |
| `Esc` | Close filter → collapse preview → clear query → hide window |

---

## Build From Source

Prerequisites: Node.js 20+, .NET 10 SDK.

```powershell
# 1. Build React UI
cd src\FindIt.UI
npm install
npm run build
cd ..\..

# 2. Build & Test .NET 10 Solution
dotnet build FindIt.sln -c Release
dotnet test FindIt.sln -c Release --no-build

# 3. Run
src\FindIt.Desktop\bin\Release\net10.0-windows\FindIt.exe
```

---

## Documentation & Links

- **GitHub Repository:** https://github.com/MHazeemShafi/findit
- **Documentation & Blueprint:** [docs/findit-planning/](https://github.com/MHazeemShafi/findit/tree/main/docs/findit-planning)
- **Releases:** https://github.com/MHazeemShafi/findit/releases
- **Issue Tracker:** https://github.com/MHazeemShafi/findit/issues
- **Security Policy:** [SECURITY.md](SECURITY.md)
- **Contributing Guide:** [CONTRIBUTING.md](CONTRIBUTING.md)
- **Changelog:** [CHANGELOG.md](CHANGELOG.md)

---

## License

FindIt is licensed under the [MIT License](LICENSE).
