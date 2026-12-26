# FindIt — Frontend / Backend Bridge Contract

> **Scope:** Applies to Option A (React + WebView2 + .NET 10). All filesystem, database, and OS operations execute exclusively in .NET; the React UI is an unprivileged presentation layer.

---

## 1. Transport & Security Hardening

- **Origin Isolation:** Local Vite build assets are served via `CoreWebView2.SetVirtualHostNameToFolderMapping("app.findit.local", uiDistPath, CoreWebView2HostResourceAccessKind.DenyCors)`.
- **Navigation Lock:** `NavigationStarting` cancels any navigation outside `https://app.findit.local/*` (external links like GitHub/Docs in About open via `ShellExecute` after explicit `https://` URL validation).
- **WebView2 Hardening (Release Builds):**
  - `AreDefaultContextMenusEnabled = false`
  - `AreDevToolsEnabled = false` (enabled only in `#if DEBUG`)
  - `IsStatusBarEnabled = false`
  - `AreHostObjectsAllowed = false` (no raw COM/`AddHostObjectToScript` exposure)
  - Strict Content-Security-Policy (`default-src 'self'; script-src 'self'; img-src 'self' data: https://thumbs.findit.local;`).
- **Transport:** `window.chrome.webview.postMessage(json)` (UI → Host) and `CoreWebView2.PostWebMessageAsJson(json)` (Host → UI).

---

## 2. Message Envelope & Versioning

Every message uses a strict, schema-versioned envelope (`v1`):

```typescript
// UI -> Host Request
export interface BridgeRequest<TPayload = unknown> {
  v: 1;
  id: string;          // UUID correlation ID
  type: string;        // Allowlisted command name (e.g., "search.query")
  payload: TPayload;
}

// Host -> UI Response
export interface BridgeResponse<TData = unknown> {
  v: 1;
  id: string;          // Matches request.id
  ok: boolean;
  data?: TData;
  error?: {
    code: BridgeErrorCode;
    message: string;   // Safe, user-friendly message (no stack traces)
  };
}

// Host -> UI Unsolicited Event
export interface BridgeEvent<TPayload = unknown> {
  v: 1;
  event: string;       // e.g., "indexing.progress", "theme.changed", "window.shown"
  payload: TPayload;
}
```

### Error Codes
`INVALID_REQUEST`, `UNKNOWN_COMMAND`, `CANCELLED`, `NOT_FOUND`, `PERMISSION_DENIED`, `DATABASE_UNAVAILABLE`, `HOTKEY_CONFLICT`, `EXTRACTION_FAILED`, `INTERNAL_ERROR`.

---

## 3. Allowlisted Commands (UI → Host)

| Command | Payload | Response / Behavior |
|---|---|---|
| `app.handshake` | `{ clientVersion }` | Returns `{ appVersion, platform, theme, reducedMotion, onboardingCompleted, capabilities }` |
| `search.query` | `{ queryId, rawQuery, filters, limit, offset }` | Cancels any older in-flight `queryId`; returns `{ queryId, results[], totalApprox, durationMs, appliedFilters }` |
| `search.cancel` | `{ queryId }` | Cancels active `CancellationTokenSource` for `queryId` |
| `preview.load` | `{ fileId, mode: "compact" \| "expanded", queryTerms[] }` | Reads/extracts safe read-only preview up to 100 KB; returns `{ fileId, kind, text, matches[], metadata, truncated, reason? }` |
| `file.open` | `{ fileId }` | Validates `fileId` exists in DB, checks file exists, opens via OS shell (`UseShellExecute = true`) |
| `file.openFolder` | `{ fileId }` | Opens `explorer.exe /select,"<canonicalPath>"` |
| `file.copyPath` | `{ fileId }` | Copies canonical path to Windows clipboard |
| `file.showProperties` | `{ fileId }` | Invokes Win32 `ShellExecuteEx` `"properties"` verb |
| `favorite.toggle` | `{ fileId, isFavorite }` | Updates `favorites` table |
| `history.list` / `history.clear` | `{ limit? }` / `{}` | Manages `recent_searches` |
| `locations.list` | `{}` | Returns indexed locations, counts, status, exclusions |
| `locations.pickFolder` | `{}` | Opens native Windows `OpenFolderDialog` and returns chosen path |
| `locations.add` / `locations.remove` | `{ path, isFullDrive, exclusions }` / `{ locationId }` | Validates path, updates DB, starts/stops indexing |
| `locations.rescan` / `locations.pause` | `{ locationId }` | Controls location indexer state |
| `files.query` | `{ search?, sortBy, sortDir, offset, limit }` | Virtualized query for Indexed Files table |
| `indexing.status` / `indexing.pause` / `indexing.resume` / `indexing.rebuild` | `{}` | Controls global indexer |
| `indexing.events` | `{ limit, severity? }` | Returns recent safe indexing activity/error rows |
| `settings.get` / `settings.update` | `{}` / `Partial<AppSettings>` | Persists settings; applies theme, startup registry, and hotkey immediately |
| `hotkey.test` | `{ modifiers, key }` | Attempts temporary registration / conflict check |
| `window.hideFloating` / `window.openMain` / `window.resizeFloating` | `{ height? }` / `{ route? }` | Native window lifecycle & smooth height sync |
| `diagnostics.export` | `{ includePaths: false }` | Writes sanitized ZIP/JSON report via native SaveFileDialog |

---

## 4. Validation & Payload Rules

- **No arbitrary paths from UI:** File actions (`file.open`, `preview.load`, etc.) accept **`fileId` (integer primary key)**, never raw filesystem paths, preventing path-traversal or arbitrary file read from the web layer.
- **Max Payload Size:** Inbound messages > `64 KB` are rejected with `INVALID_REQUEST`.
- **Stale Response Protection:** `search.query` carries a monotonically increasing `queryId`. Both the .NET host (via `CancellationTokenSource`) and React UI (ignoring responses where `response.data.queryId !== latestQueryIdRef.current`) guarantee an older search never overwrites newer results.
