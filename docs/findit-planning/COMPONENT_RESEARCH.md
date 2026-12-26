# FindIt — React Component & UI Library Research

> **Research Date:** 2026-12-26  
> **Evaluation Context:** Free & Open-Source Windows Desktop App (React + TypeScript + Vite inside WebView2).

---

## 1. Evaluation Criteria

Every candidate library or component collection was evaluated on:
1. **License compatibility with a free & open-source project** (OSI-approved permissive licenses like MIT/ISC preferred; Commons Clause restrictions flagged).
2. **WebView2 runtime cost** (CPU/GPU rasterization, bundle size, animation overhead on transparent/Acrylic windows).
3. **Accessibility** (keyboard navigation, ARIA roles, reduced motion, focus management).
4. **Maintainability** (clean TypeScript, Tailwind CSS v4/v3 compatibility, no monolithic lock-in).

---

## 2. Library & Ecosystem Findings

### 2.1 ReactBits (`https://reactbits.dev/`)
- **License:** Free tier is **MIT + Commons Clause** (verified on `reactbits.dev`). Paid Pro tier is a commercial developer-seat license.
- **Dependencies:** Copy-paste / `jsrepo` / `shadcn` CLI; individual components pull `motion`, `gsap`, or `three`.
- **Suitability Assessment:** **EXCLUDED from distributed code (visual inspiration only).**
  - *Why:* FindIt is licensed under the **MIT License**. ReactBits' free tier uses **MIT + Commons Clause**, which conflicts with clean MIT redistribution. ReactBits components may be studied for visual inspiration only and must **not** be copied into the FindIt repository.
  - *Alternative:* Build our transparent Spotlight glass shell directly with Tailwind CSS + native Windows 11 Acrylic + `motion`.

### 2.2 Aceternity UI (`https://ui.aceternity.com/`)
- **License:** Free components are permissive copy-paste; Pro blocks require a commercial license (no redistribution as component libraries).
- **Dependencies:** Tailwind CSS, `motion` (`framer-motion`), `clsx`, `tailwind-merge`.
- **Components Inspected:**
  - `Spotlight` / `Spotlight New` (`@aceternity/spotlight`, `@aceternity/spotlight-new`): Animated radial/conic SVG/CSS light beams designed for dark hero landing pages.
- **Suitability Assessment:** **NOT RECOMMENDED as-is.**
  - *Why:* Aceternity's `Spotlight` is a marketing hero beam effect, *not* a macOS Spotlight-style command palette/search bar. Using hero beam animations behind search results reduces text contrast and looks like a landing page rather than a calm desktop utility.

### 2.3 Magic UI (`https://magicui.design/`)
- **License:** Core public components are **MIT License** (verified on GitHub `magicuidesign/magicui`). Pro templates are commercial.
- **Dependencies:** Tailwind CSS, `motion`.
- **Components Inspected:**
  - `AnimatedList`, `BorderBeam`, `BlurFade`.
- **Suitability Assessment:** **SELECTIVE INSPIRATION ONLY.**
  - *Why:* `BlurFade` and subtle border/list transitions are clean and MIT-licensed, though for a high-speed search list (50+ rows updating on every keystroke), `AnimatedList` per-item mount animations can cause visual jitter. Use custom, restrained CSS/Motion transitions only on window open/close and preview expansion, not on every keystroke's result rows.

### 2.4 Motion (`https://motion.dev/`, package `motion`)
- **License:** **MIT License** (verified).
- **Maintenance:** Actively maintained (rebranded from `framer-motion` to `motion`).
- **Suitability Assessment:** **RECOMMENDED (Scoped Usage).**
  - *Usage:* `AnimatePresence` and `motion.div` with `MotionConfig reducedMotion="user"` for:
    - Floating window entrance/exit (`140ms`).
    - Preview pane expand/collapse (`160ms`).
    - Onboarding step transitions & modal/popover transitions.
  - *Guardrail:* Do **not** wrap every virtualized `SearchResultRow` in heavy Motion layout animations during live typing.

### 2.5 Lucide React (`https://lucide.dev/`, package `lucide-react`)
- **License:** **ISC License** (verified).
- **Suitability Assessment:** **RECOMMENDED.**
  - Tree-shakeable, crisp `16px–20px` stroke icons, consistent geometry, zero runtime bloat.

### 2.6 Command Palette & Virtualization Primitives (Verified Alternatives)
- **`cmdk` (MIT License):** Good reference for command-palette ARIA patterns, but FindIt's search ranking is **server/backend-driven** (SQLite FTS5 + C# ranker), whereas `cmdk` defaults to client-side filtering unless `shouldFilter={false}` is used. Building a dedicated `SearchResultList` with `@tanstack/react-virtual` (MIT) + explicit `aria-activedescendant` gives us full control over virtualized scrolling, Compact/Expanded Preview sync, and preserved text-input shortcuts (`Ctrl+A/C/V`).
- **`@tanstack/react-virtual` (MIT License):** Essential for the `IndexedFiles` table (potentially 100k+ rows) and `SearchResultList` without DOM lag.
- **Radix UI Primitives (`@radix-ui/react-dialog`, `react-popover`, `react-context-menu`, `react-tooltip`, MIT License):** Recommended for accessible focus trapping, ARIA roles, and Escape handling in dialogs, popovers, context menus, and tooltips.

---

## 3. Summary Component Strategy

| Need | Chosen Approach | License |
|---|---|---|
| Transparent Spotlight Search Bar | Custom React component + Tailwind + native Windows Acrylic (`DwmSetWindowAttribute`) | Project (OSS) |
| Window / Preview Motion | `motion` (`MotionConfig reducedMotion="user"`) | MIT |
| Icons | `lucide-react` | ISC |
| Accessible Popovers / Menus / Dialogs | Radix UI Primitives | MIT |
| Large List / Table Virtualization | `@tanstack/react-virtual` | MIT |
| Glass / Hero Effects (ReactBits, Aceternity) | Rejected (licensing / marketing-style bloat) | N/A |
