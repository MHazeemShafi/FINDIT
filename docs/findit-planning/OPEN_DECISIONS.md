# FindIt — Decisions Log & Remaining Open Decisions

## 1. Approved & Resolved Decisions

| # | Decision | Approved Choice |
|---|---|---|
| 1 | **Desktop Architecture** | React + TypeScript + Vite hosted in **Evergreen WebView2**, with a native **WPF + C#/.NET 10 LTS** backend, gated by a mandatory Phase 1 PoC |
| 2 | **FindIt License** | **MIT License** |
| 3 | **UI Libraries** | React, TypeScript, Tailwind CSS, Motion, Lucide React, Radix UI, TanStack React Virtual (ReactBits excluded from code; visual inspiration only) |
| 4 | **Windows Support** | **Windows 11** is primary; Windows 10 compatibility evaluated separately |
| 5 | **WebView2 Distribution** | **Evergreen WebView2 Runtime** |
| 6 | **Floating Search Persistence** | Keep previous floating query **in memory for 5 minutes**; clear on FindIt exit. Persisted **Recent Searches** remains a separate feature |
| 7 | **Network Locations** | **Postpone UNC network share indexing** from MVP |
| 8 | **Alpha / Beta Releases** | **Unsigned** alpha/beta builds acceptable for private testing; evaluate code signing before public release |

---

## 2. Remaining Open Decisions (Before Public v1.0 Release)

| # | Decision | Options | When Needed | Impact |
|---|---|---|---|---|
| **1** | **Public Release Code Signing** | Unsigned GitHub releases (SmartScreen warning) vs. Azure Trusted Signing / OV / EV certificate | Before public v1.0 release | Determines SmartScreen trust and recurring signing budget |
| **2** | **Windows 10 Compatibility Scope** | `SetWindowCompositionAttribute` Acrylic vs. high-opacity solid/rounded fallback | After Windows 11 Phase 1 PoC | Determines Windows 10 visual parity and support matrix |
| **3** | **GitHub Repository & Public URLs** | Resolved: `https://github.com/MHazeemShafi/findit` | Completed | Updated README, SECURITY, and About screen |
