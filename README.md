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
- **Local-First Privacy:** User data stays in `%LocalAppData%\FindItData\` (or `Data\` in Portable mode). Original files are accessed read-only.

---

## System Requirements

- **Primary Platform:** Windows 11 (21H2+ / 22H2+ / 24H2+); Windows 10 compatibility is evaluated separately.
- **.NET Runtime:** No separate .NET desktop runtime installation is required; the Windows installer and portable ZIP include the self-contained app.
- **WebView2:** Microsoft Edge Evergreen WebView2 Runtime is required and is pre-installed on Windows 11. Windows 10 systems may need a separate install; get it from the [Evergreen WebView2 Runtime page](https://developer.microsoft.com/microsoft-edge/webview2/).

---

## Installation

### Standard Windows Installer
1. Download `FindIt-Setup.exe` from [GitHub Releases](https://github.com/MHazeemShafi/findit/releases).
2. Run it to install per-user to `%LocalAppData%\Programs\FindIt`; no administrator privileges are required.
3. Launch FindIt from its Start Menu shortcut and complete the 7-step First-Run Setup Wizard. The installer can also create an optional desktop shortcut.

Release downloads include `SHA256SUMS.txt` for verifying the installer and portable ZIP.

> **Note on Unsigned Releases:** Early alpha/beta builds (`0.5.0-beta.1`) are unsigned; Windows SmartScreen may show a prompt until code signing is configured for `v1.0.0`.

### Portable Edition
1. Download `FindIt-<version>-win-x64-portable.zip` from [GitHub Releases](https://github.com/MHazeemShafi/findit/releases) and extract it to a folder you can write to.
2. Run `FindIt.exe`. The included `portable.flag` keeps settings and `index.db` in the `Data\` folder alongside the app.

### Uninstalling
- Uninstall the installed edition via **Windows Settings → Apps → Installed apps → FindIt** or its Start Menu uninstall shortcut. Uninstall also removes FindIt's startup entry.
- During interactive uninstall, FindIt asks whether to permanently delete settings and index data in `%LocalAppData%\FindItData`; declining preserves it. Silent uninstall always preserves this data.
- Portable data is stored in the extracted folder's `Data\` directory. Copy that directory elsewhere before deleting the portable folder if you want to keep the data.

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
