# Contributing to FindIt

Thank you for your interest in FindIt!

## Development Setup
1. Install **.NET 10 SDK** and **Node.js 20+** on Windows 11.
2. Build the frontend: `cd src/FindIt.UI && npm install && npm run build`.
3. Build and test the solution: `dotnet build FindIt.sln -c Release && dotnet test FindIt.sln -c Release --no-build`.

## Engineering Guidelines
- Keep all filesystem, SQLite, and OS operations in `.NET`; never expose raw filesystem APIs to the WebView2 UI.
- Preserve read-only access to user files and safe plain-text preview rendering.
- Use MIT/Apache-2.0/ISC-compatible dependencies only.
- Add unit or integration tests in `tests/` for all new indexing, extraction, or search behavior.
