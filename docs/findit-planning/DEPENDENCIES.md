# FindIt — Verified Dependencies & Licensing

> **Verification Date:** 2026-12-26  
> **Distribution Compatibility:** All selected dependencies use permissive OSI-compatible licenses (MIT, Apache-2.0, ISC) suitable for a free and open-source product.

---

## 1. Backend (.NET 10 LTS) Dependencies

| Package | Version / Status | License | Purpose | Alternatives & Why Chosen |
|---|---|---|---|---|
| **.NET 10 SDK / Runtime** | 10.0 LTS (Active through Nov 2028) | MIT | Application runtime | .NET 8 LTS (older); .NET 10 is current LTS |
| `Microsoft.Web.WebView2` | Latest stable NuGet | Microsoft WebView2 SDK License | Embeds Edge WebView2 in WPF | Native WPF (rejected per React preference) |
| `Microsoft.Data.Sqlite` | `10.0.16` | MIT | Local DB | Lucene.NET (heavier, no relational metadata store) |
| `SQLitePCLRaw.bundle_e_sqlite3` | `3.0.5` | Apache-2.0 | Native SQLite + FTS5 (`unicode61`, `trigram`), resolves `NU1903` on 2.1.11 | Bundled 2.1.11 (had GHSA-2m69-gcr7-jv3q) |
| `PdfPig` | `0.1.16` (Active) | Apache-2.0 | Pure managed read-only PDF text extraction | PdfiumViewer / Docnet (native C++ DLLs, GPL/Apache mix) |
| `DocumentFormat.OpenXml` | `3.5.1` (Active) | MIT | Read-only DOCX, PPTX, XLSX XML text extraction | NPOI / ClosedXML (heavier, Excel-only) |
| `H.NotifyIcon.Wpf` | Latest stable | MIT | Modern WPF system tray icon & context menu | Hardcodet.NotifyIcon.Wpf (older); WinForms `NotifyIcon` |
| `Velopack` | Latest stable | MIT | User-level Windows installer & auto-updater | MSIX (store/signing friction), Inno Setup (no built-in delta update) |
| `xUnit` | Latest stable | Apache-2.0 | .NET unit & integration testing | NUnit / MSTest |

---

## 2. Frontend (React + TypeScript + Vite) Dependencies

| Package | License | Purpose | Alternatives & Why Rejected |
|---|---|---|---|
| `react` / `react-dom` (19.x) | MIT | UI framework | — |
| `typescript` / `vite` | Apache-2.0 / MIT | Type safety & fast bundling | — |
| `tailwindcss` | MIT | Design token styling | Plain CSS (more boilerplate) |
| `motion` | MIT | Restrained window/preview transitions (`reducedMotion="user"`) | ReactBits (MIT + Commons Clause — OSS redistribution friction); GSAP (commercial license for some uses) |
| `lucide-react` | ISC | Crisp UI stroke icons | Heroicons (smaller set) |
| `@radix-ui/react-*` | MIT | Accessible Dialog, Popover, ContextMenu, Tooltip | Custom ARIA modals (error-prone) |
| `@tanstack/react-virtual` | MIT | Virtualized result list & 100k+ row Indexed Files table | `react-window` (less active) |
| `vitest` / `@testing-library/react` / `playwright` | MIT / Apache-2.0 | Frontend unit & E2E testing | — |
