# FindIt

**A simple, local-first way to search your Windows PC.**

FindIt is a Windows desktop search app I’m building as a personal software project. It is inspired by the quick, keyboard-focused search experience of tools like Spotlight.

It opens a small floating search window, searches indexed file names and supported file contents, and lets you preview results before opening them. The goal is to make finding files quicker without sending personal files to a cloud service.

## What it can do

- **Quick search:** Open the floating search window with `Alt + Space`.
- **File-name search:** Find files using exact, partial, prefix, and typo-tolerant matching.
- **Content search:** Search text inside supported documents and source-code files.
- **Search filters:** Narrow results by file type, extension, folder, size, modified date, and other properties.
- **Result previews:** Use compact or expanded previews to inspect matching text before opening a file.
- **Local indexing:** Search data is stored on your computer. FindIt reads original files for indexing and does not modify them.
- **Portable mode:** Keep the app and its index together in a folder.

## Supported content

| Type | Formats |
|---|---|
| Text and code | TXT, MD, HTML, CSS, JS, TS, JSX, TSX, JSON, XML, PY, JAVA, C, CPP, CS, SQL |
| Documents | PDF, DOCX, PPTX, XLSX |
| Images | PNG, JPG, JPEG, WEBP, GIF, SVG (file names and metadata) |

Image OCR is not currently included.

## Technology

- **Desktop:** C# and .NET 10 with WPF
- **User interface:** React, Vite, and CSS
- **Search and indexing:** SQLite with FTS5
- **Document support:** PdfPig and Open XML SDK

## Getting started

### Windows installer

1. Open the [FindIt Releases](https://github.com/MHazeemShafi/FINDIT/releases) page.
2. Download the latest `FindIt-Setup.exe`.
3. Run the installer. It installs for the current Windows user and does not normally need administrator access.
4. Open FindIt from the Start Menu and follow the first-run setup.

The installer and portable downloads include checksum information where provided in the release.

### Portable version

1. Download the portable ZIP from [Releases](https://github.com/MHazeemShafi/FINDIT/releases).
2. Extract it to a folder where you have write permission.
3. Run `FindIt.exe`.

Portable mode keeps its settings and search index in the app folder's `Data` directory.

## Keyboard shortcuts

| Shortcut | Action |
|---|---|
| `Alt + Space` | Show or hide quick search |
| `↑` / `↓` | Move through results |
| `Enter` | Open the selected file |
| `Shift + Enter` | Open the file's containing folder |
| `Ctrl + Shift + C` | Copy the selected file path |
| `Ctrl + P` | Toggle compact preview |
| `Ctrl + Shift + P` | Toggle expanded preview |
| `Ctrl + K` | Focus the search field |
| `Esc` | Close the current view or hide search |

## Build from source

### Requirements

- Windows
- Node.js 20 or later
- .NET 10 SDK
- Microsoft Edge WebView2 Runtime

### Build and run

```powershell
# Build the React interface
cd src\FindIt.UI
npm install
npm run build
cd ..\..

# Build and test the .NET solution
dotnet build FindIt.sln -c Release
dotnet test FindIt.sln -c Release --no-build

# Run the desktop app
src\FindIt.Desktop\bin\Release\net10.0-windows\FindIt.exe
```

## Data and privacy

FindIt stores its settings and search index locally:

- Installed version: `%LocalAppData%\FindItData\`
- Portable version: `Data\` beside the application

The app is designed to read files for indexing and search rather than change their contents. You can remove the index and settings when uninstalling, or keep them if you want to preserve your setup.

## Project status

FindIt is an actively developed personal project. Some parts of the app may change as I improve search quality, performance, installation, and the overall Windows experience. If you find a problem, please open an issue with steps to reproduce it.

## Links

- [Source repository](https://github.com/MHazeemShafi/FINDIT)
- [Releases](https://github.com/MHazeemShafi/FINDIT/releases)
- [Issues](https://github.com/MHazeemShafi/FINDIT/issues)
- [Planning and documentation](docs/findit-planning/)
- [Security policy](SECURITY.md)
- [Contributing guide](CONTRIBUTING.md)
- [Changelog](CHANGELOG.md)

## License

FindIt is licensed under the [MIT License](LICENSE).
