# FindIt — Privacy, Security & Threat Model

---

## 1. Privacy Architecture

- **Zero Cloud Dependency:** Core search, indexing, and preview operate 100% offline. No account, no login, no remote index sync.
- **No Content/Path Telemetry:** FindIt sends **zero** telemetry by default. Any future opt-in diagnostic export is local-only (saved to disk by the user) and strips file contents, filenames, and user-identifying paths by default.
- **Explicit Consent:** Only user-selected folders are indexed; full-drive indexing requires explicit opt-in during onboarding or Settings.
- **Local Storage Boundary:** Index data resides solely in `%LocalAppData%\FindIt\index.db` under the user's Windows profile ACLs. Users can pause indexing, remove locations, clear search history/favorites, or wipe & rebuild the index at any time.

---

## 2. Threat Model & Mitigations

| Threat | Vector | Mitigation | Residual Risk |
|---|---|---|---|
| **Malicious / Malformed Document** | Corrupt PDF, zip-bomb `.docx`/`.xlsx`, XML entity expansion | Pure managed readers (`PdfPig`, `DocumentFormat.OpenXml`), no COM/Office automation, `DtdProcessing.Prohibit`, 15s timeout, 500 KB text cap, per-file try/catch isolation | Newly discovered parser bugs in upstream NuGet packages; mitigated by dependency updates |
| **XSS / Active Content in Preview** | `.html` or `.svg` containing `<script>` rendered in WebView2 | Text extraction strips/escapes HTML; previews render plain text via React JSX text nodes (never `dangerouslySetInnerHTML`); SVG shown only via `<img>` with strict CSP | Low; Chromium `<img>` SVG sandbox blocks script execution |
| **WebView2 Bridge Abuse** | Compromised or unexpected script calling native commands | Origin locked to `https://app.findit.local/`, `AreHostObjectsAllowed = false`, `AreDevToolsEnabled = false` in Release, allowlisted commands only, file operations accept integer `fileId` (never raw paths) | Requires keeping WebView2 Evergreen patched via Windows Update |
| **Symlink / Reparse-Point Cycle** | Infinite directory loop or escaping excluded directory | `FileAttributes.ReparsePoint` skipped during recursive traversal | User-selected root itself being a junction is resolved canonically once |
| **Diagnostic Log Leakage** | Stack traces or debug logs recording private filenames/contents | Structured logger logs error codes and counts only; file content is never logged; paths masked in exportable diagnostics by default | Local crash dumps (if OS-generated) may contain heap memory |
| **SQLite Injection** | Malicious search query or filename (`'; DROP TABLE...`) | 100% parameterized `SqliteCommand` queries + FTS5 query token escaping | None for SQL injection |
