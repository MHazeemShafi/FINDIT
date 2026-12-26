# Security Policy

## Local-First Privacy Guarantees
- FindIt operates 100% locally. It never uploads filenames, paths, metadata, or file contents.
- Original user files are opened strictly in read-only mode (`FileAccess.Read`).
- WebView2 is restricted to `https://app.findit.local/` with host objects disabled, DevTools disabled in Release builds, and `fileId`-only bridge commands.
- Extracted document text is rendered as plain text—HTML/SVG scripts and Office macros are never executed.

## Reporting a Vulnerability
Please report security issues privately via GitHub Security Advisories at https://github.com/MHazeemShafi/findit/security/advisories/new. Do not disclose unpatched vulnerabilities publicly.
