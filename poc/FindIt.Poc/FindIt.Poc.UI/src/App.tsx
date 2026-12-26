import { useEffect, useMemo, useRef, useState } from 'react';
import { AnimatePresence, MotionConfig, motion } from 'motion/react';
import {
  FileCode2,
  FileSpreadsheet,
  FileText,
  Image as ImageIcon,
  Monitor,
  Moon,
  Presentation,
  Search,
  Sparkles,
  Sun,
  X
} from 'lucide-react';

type ThemeMode = 'system' | 'dark' | 'light';

interface DemoResult {
  id: string;
  name: string;
  location: string;
  kind: 'pdf' | 'code' | 'slides' | 'sheet' | 'image';
  matchReason: string;
  snippet: string;
  modified: string;
}

const DEMO_RESULTS: DemoResult[] = [
  {
    id: 'demo-1',
    name: 'Database_Normalization_Notes.pdf',
    location: 'Documents \\ University \\ DBMS',
    kind: 'pdf',
    matchReason: 'Demo content match',
    snippet: '...Boyce-Codd Normal Form (BCNF) eliminates transitive and partial dependencies...',
    modified: '2 days ago'
  },
  {
    id: 'demo-2',
    name: 'QueryPlanner.java',
    location: 'Projects \\ findit-core \\ src',
    kind: 'code',
    matchReason: 'Demo filename + code match',
    snippet: 'public final class QueryPlanner { // parses operator tokens and FTS5 clauses }',
    modified: 'Today'
  },
  {
    id: 'demo-3',
    name: 'Q4_Architecture_Review.pptx',
    location: 'Desktop \\ Presentations',
    kind: 'slides',
    matchReason: 'Demo slide text match',
    snippet: 'Slide 8: Local-first SQLite WAL pipeline with bounded extraction workers...',
    modified: 'Last week'
  },
  {
    id: 'demo-4',
    name: 'Customer_Onboarding_Metrics.xlsx',
    location: 'Downloads \\ Reports',
    kind: 'sheet',
    matchReason: 'Demo spreadsheet match',
    snippet: 'Sheet "Summary": Enterprise cohort retention and regional breakdown...',
    modified: '3 days ago'
  },
  {
    id: 'demo-5',
    name: 'Desktop_Mockup_Dark.png',
    location: 'Pictures \\ FindIt',
    kind: 'image',
    matchReason: 'Demo filename match',
    snippet: 'PNG Image · 2560 × 1440 · Metadata only (PoC sample)',
    modified: 'Yesterday'
  }
];

declare global {
  interface Window {
    chrome?: {
      webview?: {
        postMessage: (message: unknown) => void;
        addEventListener: (type: 'message', listener: (ev: { data: unknown }) => void) => void;
        removeEventListener: (type: 'message', listener: (ev: { data: unknown }) => void) => void;
      };
    };
  }
}

function postToHost(type: string, payload?: unknown) {
  window.chrome?.webview?.postMessage({ type, payload });
}

function ResultIcon({ kind }: { kind: DemoResult['kind'] }) {
  const cls = 'w-5 h-5 shrink-0';
  switch (kind) {
    case 'pdf':
      return <FileText className={`${cls} text-[var(--accent-primary)]`} />;
    case 'code':
      return <FileCode2 className={`${cls} text-[#35b77a]`} />;
    case 'slides':
      return <Presentation className={`${cls} text-[#e5a54b]`} />;
    case 'sheet':
      return <FileSpreadsheet className={`${cls} text-[#35b77a]`} />;
    case 'image':
      return <ImageIcon className={`${cls} text-[#a78bfa]`} />;
  }
}

export default function App() {
  const [query, setQuery] = useState('');
  const [selectedIndex, setSelectedIndex] = useState(0);
  const [themeMode, setThemeMode] = useState<ThemeMode>('system');
  const [systemDark, setSystemDark] = useState(
    () => window.matchMedia('(prefers-color-scheme: dark)').matches
  );
  const [rendererMode, setRendererMode] = useState<string>('Standard WebView2');
  const [hotkeyStatus, setHotkeyStatus] = useState<string>('Alt + Space ready');

  const inputRef = useRef<HTMLInputElement>(null);
  const containerRef = useRef<HTMLDivElement>(null);

  const effectiveTheme = themeMode === 'system' ? (systemDark ? 'dark' : 'light') : themeMode;

  useEffect(() => {
    document.documentElement.setAttribute('data-theme', effectiveTheme);
  }, [effectiveTheme]);

  useEffect(() => {
    const mq = window.matchMedia('(prefers-color-scheme: dark)');
    const onChange = (e: MediaQueryListEvent) => setSystemDark(e.matches);
    mq.addEventListener('change', onChange);
    return () => mq.removeEventListener('change', onChange);
  }, []);

  const filteredResults = useMemo(() => {
    const q = query.trim().toLowerCase();
    if (!q) return [];
    return DEMO_RESULTS.filter(
      (item) =>
        item.name.toLowerCase().includes(q) ||
        item.location.toLowerCase().includes(q) ||
        item.snippet.toLowerCase().includes(q)
    );
  }, [query]);

  useEffect(() => {
    setSelectedIndex(0);
  }, [query]);

  // Measure actual rendered height and sync to WPF host so there is zero rectangular clipping
  useEffect(() => {
    const el = containerRef.current;
    if (!el) return;
    const notifySize = () => {
      const rect = el.getBoundingClientRect();
      postToHost('window.resize', { height: Math.ceil(rect.height) });
    };
    notifySize();
    const ro = new ResizeObserver(notifySize);
    ro.observe(el);
    return () => ro.disconnect();
  }, [filteredResults.length, query]);

  // Listen for host events (window.shown, host.info)
  useEffect(() => {
    const webview = window.chrome?.webview;
    if (!webview) {
      inputRef.current?.focus();
      return;
    }

    const onMessage = (ev: { data: unknown }) => {
      const msg = ev.data as { event?: string; payload?: Record<string, unknown> };
      if (!msg?.event) return;

      if (msg.event === 'window.shown') {
        requestAnimationFrame(() => {
          inputRef.current?.focus();
          inputRef.current?.select();
          postToHost('perf.focused', {
            cycleId: msg.payload?.cycleId ?? 0,
            hasFocus: document.activeElement === inputRef.current
          });
        });
      } else if (msg.event === 'host.info') {
        if (typeof msg.payload?.rendererMode === 'string') {
          setRendererMode(msg.payload.rendererMode);
        }
        if (typeof msg.payload?.hotkeyStatus === 'string') {
          setHotkeyStatus(msg.payload.hotkeyStatus);
        }
        if (typeof msg.payload?.systemDark === 'boolean') {
          setSystemDark(msg.payload.systemDark);
        }
      } else if (msg.event === 'theme.set') {
        const mode = msg.payload?.mode as ThemeMode | undefined;
        if (mode) setThemeMode(mode);
      } else if (msg.event === 'demo.setQuery') {
        const q = msg.payload?.query;
        if (typeof q === 'string') setQuery(q);
      }
    };

    webview.addEventListener('message', onMessage);
    postToHost('ui.ready');
    return () => webview.removeEventListener('message', onMessage);
  }, []);

  const cycleTheme = () => {
    const next: ThemeMode =
      themeMode === 'system' ? 'dark' : themeMode === 'dark' ? 'light' : 'system';
    setThemeMode(next);
    postToHost('theme.changed', { mode: next, effective: next === 'system' ? (systemDark ? 'dark' : 'light') : next });
  };

  const handleKeyDown = (e: React.KeyboardEvent<HTMLInputElement>) => {
    if (e.key === 'ArrowDown' && filteredResults.length > 0) {
      e.preventDefault();
      setSelectedIndex((i) => Math.min(i + 1, filteredResults.length - 1));
    } else if (e.key === 'ArrowUp' && filteredResults.length > 0) {
      e.preventDefault();
      setSelectedIndex((i) => Math.max(i - 1, 0));
    } else if (e.key === 'Escape') {
      e.preventDefault();
      if (query.length > 0) {
        setQuery('');
      } else {
        postToHost('window.hide');
      }
    }
  };

  const showResults = query.trim().length > 0;

  return (
    <MotionConfig reducedMotion="user">
      <div className="w-full h-full flex items-start justify-center bg-transparent">
        <motion.div
          ref={containerRef}
          initial={{ opacity: 0, scale: 0.985 }}
          animate={{ opacity: 1, scale: 1 }}
          transition={{ duration: 0.14, ease: [0.2, 0, 0, 1] }}
          className="w-full rounded-[18px] border border-[var(--border-glass)] bg-[var(--bg-glass)] text-[var(--text-primary)] overflow-hidden"
        >
          {/* Top Search Bar (64px) */}
          <div className="h-[64px] px-5 flex items-center gap-3.5 border-b border-[var(--border-subtle)]">
            <Search className="w-5 h-5 text-[var(--accent-primary)] shrink-0" />
            <input
              ref={inputRef}
              type="text"
              value={query}
              onChange={(e) => setQuery(e.target.value)}
              onKeyDown={handleKeyDown}
              placeholder="Search files, documents, and code (PoC demo)..."
              aria-label="FindIt PoC Search Input"
              autoFocus
              className="flex-1 bg-transparent text-[23px] leading-[1.3] font-normal text-[var(--text-primary)] placeholder:text-[var(--text-secondary)] outline-none"
            />
            {query && (
              <button
                type="button"
                onClick={() => {
                  setQuery('');
                  inputRef.current?.focus();
                }}
                aria-label="Clear search"
                className="p-1.5 rounded-lg text-[var(--text-secondary)] hover:text-[var(--text-primary)] hover:bg-[var(--state-hover)] transition-colors"
              >
                <X className="w-4 h-4" />
              </button>
            )}
            <button
              type="button"
              onClick={cycleTheme}
              title={`Theme: ${themeMode} (${effectiveTheme})`}
              aria-label={`Theme: ${themeMode}`}
              className="flex items-center gap-1.5 px-2.5 py-1 rounded-lg text-[11.5px] font-medium border border-[var(--border-subtle)] text-[var(--text-secondary)] hover:text-[var(--text-primary)] hover:bg-[var(--state-hover)] transition-colors"
            >
              {themeMode === 'system' ? (
                <Monitor className="w-3.5 h-3.5" />
              ) : themeMode === 'dark' ? (
                <Moon className="w-3.5 h-3.5" />
              ) : (
                <Sun className="w-3.5 h-3.5" />
              )}
              <span className="capitalize">{themeMode}</span>
            </button>
          </div>

          {/* Expandable Results / Quick Hints */}
          <AnimatePresence initial={false}>
            {showResults ? (
              <motion.div
                key="results"
                initial={{ opacity: 0 }}
                animate={{ opacity: 1 }}
                exit={{ opacity: 0 }}
                transition={{ duration: 0.12 }}
                className="px-2.5 py-2"
              >
                <div className="px-2.5 pb-1.5 flex items-center justify-between text-[11.5px] text-[var(--text-secondary)]">
                  <span className="flex items-center gap-1.5">
                    <Sparkles className="w-3.5 h-3.5 text-[var(--accent-primary)]" />
                    Sample Demonstration Results (PoC — not real filesystem search)
                  </span>
                  <span>{filteredResults.length} shown</span>
                </div>

                {filteredResults.length > 0 ? (
                  <ul role="listbox" aria-label="Sample results" className="space-y-1">
                    {filteredResults.map((item, idx) => {
                      const selected = idx === selectedIndex;
                      return (
                        <li
                          key={item.id}
                          role="option"
                          aria-selected={selected}
                          onMouseEnter={() => setSelectedIndex(idx)}
                          onClick={() => setSelectedIndex(idx)}
                          className={`px-3 py-2.5 rounded-[10px] flex items-start gap-3 cursor-pointer transition-colors ${
                            selected
                              ? 'bg-[var(--accent-subtle)]'
                              : 'hover:bg-[var(--state-hover)]'
                          }`}
                        >
                          <div className="mt-0.5">
                            <ResultIcon kind={item.kind} />
                          </div>
                          <div className="min-w-0 flex-1">
                            <div className="flex items-center justify-between gap-2">
                              <span className="text-[14.5px] font-medium truncate">
                                {item.name}
                              </span>
                              <span className="text-[11.5px] text-[var(--text-secondary)] shrink-0">
                                {item.modified}
                              </span>
                            </div>
                            <div className="text-[12px] text-[var(--text-secondary)] truncate">
                              {item.location} ·{' '}
                              <span className="text-[var(--accent-primary)]">
                                {item.matchReason}
                              </span>
                            </div>
                            <div className="text-[12px] text-[var(--text-secondary)] truncate mt-0.5 opacity-90">
                              {item.snippet}
                            </div>
                          </div>
                        </li>
                      );
                    })}
                  </ul>
                ) : (
                  <div className="py-7 text-center text-[13.5px] text-[var(--text-secondary)]">
                    No sample demonstration items match "{query}". Try{" "}
                    <button
                      type="button"
                      onClick={() => setQuery('database')}
                      className="text-[var(--accent-primary)] hover:underline"
                    >
                      database
                    </button>
                    ,{" "}
                    <button
                      type="button"
                      onClick={() => setQuery('java')}
                      className="text-[var(--accent-primary)] hover:underline"
                    >
                      java
                    </button>
                    , or{" "}
                    <button
                      type="button"
                      onClick={() => setQuery('pptx')}
                      className="text-[var(--accent-primary)] hover:underline"
                    >
                      pptx
                    </button>
                    .
                  </div>
                )}
              </motion.div>
            ) : (
              <div className="px-5 py-2.5 flex items-center justify-between text-[12px] text-[var(--text-secondary)]">
                <div className="flex items-center gap-2">
                  <span>Try sample:</span>
                  {['database', 'java', 'pptx', 'png'].map((sample) => (
                    <button
                      key={sample}
                      type="button"
                      onClick={() => {
                        setQuery(sample);
                        inputRef.current?.focus();
                      }}
                      className="px-2 py-0.5 rounded-md bg-[var(--bg-elevated)] text-[var(--text-primary)] hover:bg-[var(--accent-subtle)] transition-colors"
                    >
                      {sample}
                    </button>
                  ))}
                </div>
                <span className="text-[11.5px] opacity-85">Phase 1A PoC</span>
              </div>
            )}
          </AnimatePresence>

          {/* Footer Status & Key Hints */}
          <div className="px-5 py-2 border-t border-[var(--border-subtle)] flex items-center justify-between text-[11.5px] text-[var(--text-secondary)]">
            <div className="flex items-center gap-3">
              <span>{rendererMode}</span>
              <span>·</span>
              <span>{hotkeyStatus}</span>
            </div>
            <div className="flex items-center gap-3">
              <span>↑↓ Navigate</span>
              <span>Esc Clear / Hide</span>
            </div>
          </div>
        </motion.div>
      </div>
    </MotionConfig>
  );
}
