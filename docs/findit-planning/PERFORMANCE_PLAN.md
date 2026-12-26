# FindIt — Performance, Reliability & Resource Plan

> **Note:** All numbers below are **engineering targets (goals)** to be measured after implementation on the defined reference profile—not claimed or achieved benchmarks.

---

## 1. Reference Benchmark Profile (To Be Used in Phase 7)

- **Reference Hardware Profile:** Mid-range Windows 11 laptop (e.g., 8-core / 16-thread CPU, 16 GB RAM, NVMe SSD, 1920×1080 @ 125% scaling + secondary 2560×1440 @ 100% monitor).
- **Reference Dataset:**
  - *Small:* 10,000 files (~2,000 PDF/Office, ~5,000 code/text, ~3,000 images/other).
  - *Large:* 250,000 files (~25,000 PDF/Office, ~100,000 code/text, ~125,000 images/other).
- **Measurement Protocol:** Separate Cold (first query after launch) and Warm (cached SQLite page cache) runs; report **p50** and **p95** over 50 representative queries.

---

## 2. Target Resource Budgets (Goals)

| Metric | Target Goal (p95) | Mechanism |
|---|---|---|
| Floating window show & input focus (`Alt + Space`) | `< 250 ms` | Pre-warmed hidden WebView2 window + zero blocking I/O on show |
| Indexed search response (250k files, warm) | `< 200 ms` | SQLite WAL + indexed `files` columns + FTS5 `trigram`/`unicode61` + `LIMIT 50` |
| Typing-to-UI frame stability | 60 fps, zero dropped keystrokes | 75 ms adaptive debounce + `queryId` cancellation + `@tanstack/react-virtual` |
| Idle memory footprint (tray + pre-warmed floating bar) | `< 160 MB` total (measured in Phase 1 PoC) | Shared `CoreWebView2Environment`, lazy `MainWindow` creation |
| Background indexing CPU (Low-Resource mode) | `< 15%` CPU | Single extraction worker, `BelowNormal` priority, 10 ms yield |
| Background indexing CPU (Normal mode) | Bounded (`<= 50%` cores) | Bounded `Channel` worker pool, batched 300-row transactions |

---

## 3. Reliability & Backpressure Controls

- **Bounded Queues:** `BoundedChannelOptions(capacity: 5000)` with `Wait` mode prevents unbounded memory growth during 250k+ file discovery.
- **Query Timeouts:** Search queries enforce a `1500 ms` `CancellationToken` timeout so pathological FTS5 queries never hang the backend.
- **Crash & Power-Loss Recovery:** SQLite WAL + `synchronous=NORMAL` protects DB structure; incomplete `indexing_jobs` resume via startup reconciliation.
