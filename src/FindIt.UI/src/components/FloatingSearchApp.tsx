import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { AnimatePresence, MotionConfig, motion } from 'motion/react';
import * as Popover from '@radix-ui/react-popover';
import {
  ChevronDown,
  ChevronUp,
  Copy,
  ExternalLink,
  FileCode2,
  FileSpreadsheet,
  FileText,
  Filter,
  Folder,
  FolderOpen,
  History,
  Image as ImageIcon,
  Maximize2,
  Minimize2,
  Presentation,
  Search,
  Settings2,
  SlidersHorizontal,
  Star,
  X
} from 'lucide-react';
import { bridge, type HandshakeData, type ThemePreference } from '../bridge/client';

interface SnippetSegment {
  text: string;
  isMatch: boolean;
}

interface SearchResultItem {
  fileId: number;
  fileName: string;
  displayPath: string;
  parentPath: string;
  extension: string;
  category: string;
  isDirectory: boolean;
  sizeBytes: number;
  modifiedUtc: number;
  contentStatus: string;
  isFavorite: boolean;
  matchTier: number;
  score: number;
  matchExplanation: string;
  nameHighlights: SnippetSegment[];
  contentSnippet: SnippetSegment[];
}

interface SearchResultPayload {
  queryId: number;
  results: SearchResultItem[];
  totalMatched: number;
  durationMs: number;
  parseHint: string | null;
}

interface PreviewMatchSpan {
  start: number;
  length: number;
}

interface PreviewPayload {
  fileId: number;
  fileName: string;
  displayPath: string;
  category: string;
  extension: string;
  sizeBytes: number;
  modifiedUtc: number;
  contentStatus: string;
  isFavorite: boolean;
  previewKind: 'text' | 'image' | 'unsupported' | 'error';
  text: string;
  truncated: boolean;
  matches: PreviewMatchSpan[];
  fallbackReason: string | null;
}

interface RecentSearchRecord {
  id: number;
  query: string;
  lastUsedUtc: number;
}

function formatBytes(bytes: number): string {
  if (bytes <= 0) return '0 B';
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}

function ResultIcon({ category, extension, isDirectory }: { category: string; extension: string; isDirectory: boolean }) {
  const cls = 'w-5 h-5 shrink-0';
  if (isDirectory) return <Folder className={`${cls} text-[#e5a54b]`} />;
  if (extension === 'pptx' || extension === 'ppt') return <Presentation className={`${cls} text-[#e5a54b]`} />;
  if (extension === 'xlsx' || extension === 'xls') return <FileSpreadsheet className={`${cls} text-[#35b77a]`} />;
  if (category === 'code') return <FileCode2 className={`${cls} text-[#35b77a]`} />;
  if (category === 'image') return <ImageIcon className={`${cls} text-[#a78bfa]`} />;
  return <FileText className={`${cls} text-[var(--accent-primary)]`} />;
}

function HighlightedSegments({ segments }: { segments: SnippetSegment[] }) {
  return (
    <>
      {segments.map((seg, i) =>
        seg.isMatch ? (
          <mark
            key={i}
            className="bg-[var(--accent-subtle)] text-[var(--text-primary)] rounded-[3px] px-0.5 font-semibold"
          >
            {seg.text}
          </mark>
        ) : (
          <span key={i}>{seg.text}</span>
        )
      )}
    </>
  );
}

export function FloatingSearchApp() {
  const [query, setQuery] = useState('');
  const [results, setResults] = useState<SearchResultItem[]>([]);
  const [totalMatched, setTotalMatched] = useState(0);
  const [searchDurationMs, setSearchDurationMs] = useState<number | null>(null);
  const [parseHint, setParseHint] = useState<string | null>(null);
  const [isSearching, setIsSearching] = useState(false);
  const [selectedIndex, setSelectedIndex] = useState(0);

  const [recentSearches, setRecentSearches] = useState<RecentSearchRecord[]>([]);
  const [previewMode, setPreviewMode] = useState<'none' | 'compact' | 'expanded'>('compact');
  const [preview, setPreview] = useState<PreviewPayload | null>(null);
  const [activeMatchIndex, setActiveMatchIndex] = useState(0);
  const [filterOpen, setFilterOpen] = useState(false);
  const [toast, setToast] = useState<string | null>(null);
  const [indexingState, setIndexingState] = useState<string>('idle');

  const [themeMode, setThemeMode] = useState<ThemePreference>('system');
  const [reducedMotion, setReducedMotion] = useState(false);
  const [ttlMinutes, setTtlMinutes] = useState(5);
  const [resultLimit, setResultLimit] = useState(50);
  const [debounceMs, setDebounceMs] = useState(75);
  const [saveHistory, setSaveHistory] = useState(true);
  const [systemDark, setSystemDark] = useState(
    () => window.matchMedia('(prefers-color-scheme: dark)').matches
  );
  const [hotkeyLabel, setHotkeyLabel] = useState('Alt + Space');

  const inputRef = useRef<HTMLInputElement>(null);
  const containerRef = useRef<HTMLDivElement>(null);
  const lastQueryUpdatedAtRef = useRef<number>(Date.now());
  const queryRef = useRef('');
  queryRef.current = query;
  const latestQueryIdRef = useRef(0);

  const effectiveTheme = themeMode === 'system' ? (systemDark ? 'dark' : 'light') : themeMode;
  const selectedItem = results[selectedIndex] ?? null;

  useEffect(() => {
    document.documentElement.setAttribute('data-theme', effectiveTheme);
  }, [effectiveTheme]);

  useEffect(() => {
    const mq = window.matchMedia('(prefers-color-scheme: dark)');
    const onChange = (e: MediaQueryListEvent) => setSystemDark(e.matches);
    mq.addEventListener('change', onChange);
    return () => mq.removeEventListener('change', onChange);
  }, []);

  const showToast = useCallback((msg: string) => {
    setToast(msg);
    setTimeout(() => setToast((cur) => (cur === msg ? null : cur)), 2000);
  }, []);

  const loadRecentSearches = useCallback(async () => {
    try {
      const list = await bridge.request<RecentSearchRecord[]>('history.list');
      setRecentSearches(list);
    } catch {
      // ignore
    }
  }, []);

  // Resize native WPF window cleanly to fit content & preview pane
  useEffect(() => {
    const el = containerRef.current;
    if (!el) return;
    const targetWidth =
      results.length > 0 && previewMode !== 'none'
        ? previewMode === 'expanded'
          ? 940
          : 860
        : 700;

    const notifySize = () => {
      const rect = el.getBoundingClientRect();
      void bridge
        .request('window.resizeFloating', { height: Math.ceil(rect.height), width: targetWidth })
        .catch(() => {});
    };
    notifySize();
    const ro = new ResizeObserver(notifySize);
    ro.observe(el);
    return () => ro.disconnect();
  }, [results.length, query, previewMode, recentSearches.length]);

  // Debounced live search with monotonic queryId stale-response protection
  useEffect(() => {
    const trimmed = query.trim();
    if (!trimmed) {
      latestQueryIdRef.current++;
      void bridge.request('search.cancel').catch(() => {});
      setResults([]);
      setTotalMatched(0);
      setSearchDurationMs(null);
      setParseHint(null);
      setPreview(null);
      setIsSearching(false);
      return;
    }

    const qId = ++latestQueryIdRef.current;
    setIsSearching(true);

    const timer = setTimeout(async () => {
      try {
        const res = await bridge.request<SearchResultPayload>('search.query', {
          queryId: qId,
          rawQuery: trimmed,
          limit: resultLimit
        });
        if (res.queryId !== latestQueryIdRef.current) return;

        setResults(res.results);
        setTotalMatched(res.totalMatched);
        setSearchDurationMs(res.durationMs);
        setParseHint(res.parseHint);
        setSelectedIndex(0);
      } catch {
        // Cancelled or transient error
      } finally {
        if (qId === latestQueryIdRef.current) {
          setIsSearching(false);
        }
      }
    }, debounceMs);

    return () => clearTimeout(timer);
  }, [query, resultLimit, debounceMs]);

  // Load preview when selectedItem or previewMode changes
  useEffect(() => {
    if (!selectedItem || previewMode === 'none') {
      setPreview(null);
      return;
    }

    let cancelled = false;
    const terms = query
      .trim()
      .split(/\s+/)
      .filter((t) => t.length > 0 && !t.includes(':'))
      .map((t) => t.replace(/^"|"$/g, ''));

    void bridge
      .request<PreviewPayload>('preview.load', {
        fileId: selectedItem.fileId,
        mode: previewMode,
        queryTerms: terms
      })
      .then((p) => {
        if (!cancelled) {
          setPreview(p);
          setActiveMatchIndex(0);
        }
      })
      .catch(() => {
        if (!cancelled) setPreview(null);
      });

    return () => {
      cancelled = true;
    };
  }, [selectedItem, previewMode, query]);

  // Host lifecycle & events
  useEffect(() => {
    const unsubShown = bridge.on('window.shown', (raw) => {
      const payload = (raw ?? {}) as { cycleId?: number };
      const ttlMs = ttlMinutes * 60 * 1000;
      if (queryRef.current && (ttlMinutes === 0 || Date.now() - lastQueryUpdatedAtRef.current > ttlMs)) {
        setQuery('');
      }
      void loadRecentSearches();
      requestAnimationFrame(() => {
        inputRef.current?.focus();
        inputRef.current?.select();
        void bridge
          .request('perf.focused', {
            cycleId: payload.cycleId ?? 0,
            hasFocus: document.activeElement === inputRef.current
          })
          .catch(() => {});
      });
    });

    const unsubSettings = bridge.on('settings.changed', (raw) => {
      const s = raw as HandshakeData['settings'] & { systemDark?: boolean };
      if (!s) return;
      if (s.theme) setThemeMode(s.theme);
      if (typeof s.reducedMotion === 'boolean') setReducedMotion(s.reducedMotion);
      if (typeof s.floatingQueryTtlMinutes === 'number') setTtlMinutes(s.floatingQueryTtlMinutes);
      if (typeof s.resultLimit === 'number') setResultLimit(s.resultLimit);
      if (typeof s.searchDebounceMs === 'number') setDebounceMs(s.searchDebounceMs);
      if (typeof s.saveSearchHistory === 'boolean') setSaveHistory(s.saveSearchHistory);
      if (s.defaultPreviewMode) setPreviewMode(s.defaultPreviewMode);
      if (typeof s.systemDark === 'boolean') setSystemDark(s.systemDark);
      if (s.hotkey?.displayText) setHotkeyLabel(s.hotkey.displayText);
    });

    const unsubProgress = bridge.on('indexing.progress', (raw) => {
      const st = raw as { state?: string };
      if (st?.state) setIndexingState(st.state);
    });

    const unsubTheme = bridge.on('theme.set', (raw) => {
      const p = raw as { mode?: ThemePreference };
      if (p?.mode) setThemeMode(p.mode);
    });

    const unsubDemo = bridge.on('demo.setQuery', (raw) => {
      const p = raw as { query?: string };
      if (typeof p?.query === 'string') {
        lastQueryUpdatedAtRef.current = Date.now();
        setQuery(p.query);
      }
    });

    void bridge
      .request<HandshakeData>('app.handshake', { clientVersion: '0.5.0-batch2' })
      .then((data) => {
        setThemeMode(data.settings.theme);
        setReducedMotion(data.settings.reducedMotion);
        setTtlMinutes(data.settings.floatingQueryTtlMinutes);
        setResultLimit(data.settings.resultLimit);
        setDebounceMs(data.settings.searchDebounceMs);
        setSaveHistory(data.settings.saveSearchHistory);
        setPreviewMode(data.settings.defaultPreviewMode);
        setSystemDark(data.systemDark);
        setHotkeyLabel(
          data.hotkeyStatus.isRegistered
            ? data.hotkeyStatus.displayText
            : `${data.hotkeyStatus.displayText} (conflict)`
        );
        return bridge.request('ui.ready', {});
      })
      .then(() => loadRecentSearches())
      .catch(() => {
        inputRef.current?.focus();
      });

    return () => {
      unsubShown();
      unsubSettings();
      unsubProgress();
      unsubTheme();
      unsubDemo();
    };
  }, [ttlMinutes, loadRecentSearches]);

  const handleQueryChange = (val: string) => {
    lastQueryUpdatedAtRef.current = Date.now();
    setQuery(val);
  };

  const appendFilterToken = (token: string) => {
    const next = query.trim() ? `${query.trim()} ${token}` : token;
    handleQueryChange(next);
    setFilterOpen(false);
    inputRef.current?.focus();
  };

  const openResult = async (item: SearchResultItem, folderOnly: boolean) => {
    if (query.trim() && saveHistory) {
      void bridge.request('history.record', { query: query.trim() }).catch(() => {});
    }
    try {
      await bridge.request(folderOnly ? 'file.openFolder' : 'file.open', { fileId: item.fileId });
      void bridge.request('window.hideFloating').catch(() => {});
    } catch (err) {
      showToast(err instanceof Error ? err.message : 'Could not open item.');
    }
  };

  const toggleFavorite = async (item: SearchResultItem) => {
    const next = !item.isFavorite;
    setResults((prev) =>
      prev.map((r) => (r.fileId === item.fileId ? { ...r, isFavorite: next } : r))
    );
    await bridge.request('favorite.toggle', { fileId: item.fileId, isFavorite: next }).catch(() => {});
    showToast(next ? 'Added to Favorites' : 'Removed from Favorites');
  };

  const copyPath = async (item: SearchResultItem) => {
    await bridge.request('file.copyPath', { fileId: item.fileId }).catch(() => {});
    showToast('Path copied to clipboard');
  };

  const handleKeyDown = (e: React.KeyboardEvent<HTMLInputElement>) => {
    if (e.key === 'ArrowDown' && results.length > 0) {
      e.preventDefault();
      setSelectedIndex((i) => Math.min(i + 1, results.length - 1));
    } else if (e.key === 'ArrowUp' && results.length > 0) {
      e.preventDefault();
      setSelectedIndex((i) => Math.max(i - 1, 0));
    } else if (e.key === 'Enter' && selectedItem) {
      e.preventDefault();
      void openResult(selectedItem, e.shiftKey);
    } else if (e.ctrlKey && e.shiftKey && e.key.toLowerCase() === 'c' && selectedItem) {
      e.preventDefault();
      void copyPath(selectedItem);
    } else if (e.ctrlKey && e.key.toLowerCase() === 'p') {
      e.preventDefault();
      if (e.shiftKey) {
        setPreviewMode((m) => (m === 'expanded' ? 'compact' : 'expanded'));
      } else {
        setPreviewMode((m) => (m === 'none' ? 'compact' : 'none'));
      }
    } else if (e.ctrlKey && e.key.toLowerCase() === 'k') {
      e.preventDefault();
      inputRef.current?.focus();
      inputRef.current?.select();
    } else if (e.key === 'Escape') {
      e.preventDefault();
      if (filterOpen) {
        setFilterOpen(false);
      } else if (previewMode === 'expanded') {
        setPreviewMode('compact');
      } else if (query.length > 0) {
        setQuery('');
      } else {
        void bridge.request('window.hideFloating').catch(() => {});
      }
    }
  };

  const previewTextSlices = useMemo(() => {
    if (!preview || preview.previewKind !== 'text') return null;
    if (preview.matches.length === 0) return [{ text: preview.text, isMatch: false, isActive: false }];

    const out: { text: string; isMatch: boolean; isActive: boolean }[] = [];
    let cursor = 0;
    preview.matches.forEach((m, idx) => {
      if (m.start < cursor) return;
      if (m.start > cursor) out.push({ text: preview.text.slice(cursor, m.start), isMatch: false, isActive: false });
      out.push({
        text: preview.text.slice(m.start, m.start + m.length),
        isMatch: true,
        isActive: idx === activeMatchIndex
      });
      cursor = m.start + m.length;
    });
    if (cursor < preview.text.length) {
      out.push({ text: preview.text.slice(cursor), isMatch: false, isActive: false });
    }
    return out;
  }, [preview, activeMatchIndex]);

  const showResults = query.trim().length > 0;

  return (
    <MotionConfig reducedMotion={reducedMotion ? 'always' : 'user'}>
      <div className="w-full h-full flex items-start justify-center bg-transparent">
        <motion.div
          ref={containerRef}
          initial={{ opacity: 0, scale: 0.985 }}
          animate={{ opacity: 1, scale: 1 }}
          transition={{ duration: 0.14, ease: [0.2, 0, 0, 1] }}
          className="w-full rounded-[18px] border border-[var(--border-glass)] bg-[var(--bg-glass)] text-[var(--text-primary)] overflow-hidden"
        >
          {/* Top Search Bar (64px) */}
          <div className="h-[64px] px-5 flex items-center gap-3 border-b border-[var(--border-subtle)]">
            <Search className="w-5 h-5 text-[var(--accent-primary)] shrink-0" />
            <input
              ref={inputRef}
              type="text"
              value={query}
              onChange={(e) => handleQueryChange(e.target.value)}
              onKeyDown={handleKeyDown}
              placeholder="Search files, documents, and code..."
              aria-label="FindIt Search Input"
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
                className="p-1.5 rounded-lg text-[var(--text-secondary)] hover:text-[var(--text-primary)] hover:bg-[var(--state-hover)]"
              >
                <X className="w-4 h-4" />
              </button>
            )}

            <Popover.Root open={filterOpen} onOpenChange={setFilterOpen}>
              <Popover.Trigger asChild>
                <button
                  type="button"
                  title="Visual Filters"
                  aria-label="Visual Filters"
                  className="p-1.5 rounded-lg text-[var(--text-secondary)] hover:text-[var(--text-primary)] hover:bg-[var(--state-hover)]"
                >
                  <SlidersHorizontal className="w-4 h-4" />
                </button>
              </Popover.Trigger>
              <Popover.Portal>
                <Popover.Content
                  sideOffset={8}
                  align="end"
                  className="w-64 p-3 rounded-xl bg-[var(--bg-surface)] border border-[var(--border-glass)] shadow-xl text-[var(--text-primary)] space-y-2.5 z-50"
                >
                  <div className="text-[11.5px] font-semibold uppercase tracking-wider text-[var(--text-tertiary)] flex items-center gap-1.5">
                    <Filter className="w-3.5 h-3.5" />
                    Quick Filters
                  </div>
                  <div className="flex flex-wrap gap-1.5">
                    {[
                      { label: 'PDFs', token: 'type:pdf' },
                      { label: 'Documents', token: 'type:doc' },
                      { label: 'Code', token: 'type:code' },
                      { label: 'Images', token: 'type:image' },
                      { label: 'Last 7 days', token: 'modified:7d' },
                      { label: 'Favorites', token: 'is:favorite' }
                    ].map((f) => (
                      <button
                        key={f.token}
                        type="button"
                        onClick={() => appendFilterToken(f.token)}
                        className="px-2.5 py-1 rounded-md text-[12px] bg-[var(--bg-elevated)] hover:bg-[var(--accent-subtle)] hover:text-[var(--accent-primary)] transition-colors"
                      >
                        {f.label}
                      </button>
                    ))}
                  </div>
                </Popover.Content>
              </Popover.Portal>
            </Popover.Root>

            <button
              type="button"
              onClick={() => void bridge.request('window.openMain', { route: 'home' }).catch(() => {})}
              title="Open FindIt Library & Settings"
              aria-label="Open FindIt Library & Settings"
              className="p-1.5 rounded-lg text-[var(--text-secondary)] hover:text-[var(--text-primary)] hover:bg-[var(--state-hover)]"
            >
              <Settings2 className="w-4 h-4" />
            </button>
          </div>

          {parseHint && (
            <div className="px-5 py-1.5 bg-[var(--bg-elevated)] text-[11.5px] text-[var(--status-warning)] border-b border-[var(--border-subtle)]">
              {parseHint}
            </div>
          )}

          {/* Body: Results + Preview OR Empty/Recent State */}
          <AnimatePresence initial={false}>
            {showResults ? (
              <motion.div
                key="results-split"
                initial={{ opacity: 0 }}
                animate={{ opacity: 1 }}
                exit={{ opacity: 0 }}
                transition={{ duration: 0.12 }}
                className="flex max-h-[480px]"
              >
                {/* Left: Result List */}
                <div className={`flex-1 min-w-0 overflow-y-auto p-2.5 ${previewMode !== 'none' && selectedItem ? 'border-r border-[var(--border-subtle)]' : ''}`}>
                  {results.length > 0 ? (
                    <ul role="listbox" aria-label="Search results" className="space-y-1">
                      {results.map((item, idx) => {
                        const selected = idx === selectedIndex;
                        return (
                          <li
                            key={item.fileId}
                            role="option"
                            aria-selected={selected}
                            onMouseEnter={() => setSelectedIndex(idx)}
                            onClick={() => setSelectedIndex(idx)}
                            onDoubleClick={() => void openResult(item, false)}
                            className={`px-3 py-2.5 rounded-[10px] flex items-start gap-3 cursor-pointer transition-colors ${
                              selected ? 'bg-[var(--accent-subtle)]' : 'hover:bg-[var(--state-hover)]'
                            }`}
                          >
                            <div className="mt-0.5">
                              <ResultIcon
                                category={item.category}
                                extension={item.extension}
                                isDirectory={item.isDirectory}
                              />
                            </div>
                            <div className="min-w-0 flex-1">
                              <div className="flex items-center justify-between gap-2">
                                <span className="text-[14.5px] font-medium truncate">
                                  <HighlightedSegments segments={item.nameHighlights} />
                                </span>
                                <div className="flex items-center gap-1.5 shrink-0">
                                  <button
                                    type="button"
                                    onClick={(e) => {
                                      e.stopPropagation();
                                      void toggleFavorite(item);
                                    }}
                                    aria-label={item.isFavorite ? 'Remove favorite' : 'Add favorite'}
                                    className="p-0.5 rounded hover:bg-[var(--state-hover)]"
                                  >
                                    <Star
                                      className={`w-3.5 h-3.5 ${
                                        item.isFavorite
                                          ? 'fill-[#e5a54b] text-[#e5a54b]'
                                          : 'text-[var(--text-tertiary)]'
                                      }`}
                                    />
                                  </button>
                                  <span className="text-[11px] text-[var(--text-secondary)]">
                                    {item.isDirectory ? 'folder' : item.extension || item.category}
                                  </span>
                                </div>
                              </div>
                              <div className="text-[12px] text-[var(--text-secondary)] truncate">
                                {item.parentPath} ·{' '}
                                <span className="text-[var(--accent-primary)]">{item.matchExplanation}</span>
                              </div>
                              {item.contentSnippet.length > 0 && (
                                <div className="text-[12px] text-[var(--text-secondary)] truncate mt-0.5 opacity-95">
                                  <HighlightedSegments segments={item.contentSnippet} />
                                </div>
                              )}
                            </div>
                          </li>
                        );
                      })}
                    </ul>
                  ) : (
                    <div className="py-10 px-4 text-center text-[13.5px] text-[var(--text-secondary)] space-y-1.5">
                      <div>
                        {isSearching
                          ? 'Searching local index...'
                          : `No matching indexed items found for "${query}".`}
                      </div>
                      {!isSearching && (
                        <div className="text-[12px] text-[var(--text-tertiary)]">
                          Try relaxing filters, checking Indexed Locations, or waiting for background extraction.
                        </div>
                      )}
                    </div>
                  )}
                </div>

                {/* Right: Compact / Expanded Preview */}
                {previewMode !== 'none' && selectedItem && (
                  <div
                    className={`${
                      previewMode === 'expanded' ? 'w-[440px]' : 'w-[300px]'
                    } shrink-0 flex flex-col bg-[var(--bg-surface)]/40 overflow-hidden`}
                  >
                    <div className="px-3.5 py-2.5 border-b border-[var(--border-subtle)] flex items-center justify-between gap-2">
                      <span className="text-[12.5px] font-semibold truncate" title={selectedItem.displayPath}>
                        {selectedItem.fileName}
                      </span>
                      <div className="flex items-center gap-1 shrink-0">
                        <button
                          type="button"
                          title={previewMode === 'expanded' ? 'Compact Preview' : 'Expanded Preview (Ctrl+Shift+P)'}
                          onClick={() =>
                            setPreviewMode((m) => (m === 'expanded' ? 'compact' : 'expanded'))
                          }
                          className="p-1 rounded hover:bg-[var(--state-hover)] text-[var(--text-secondary)]"
                        >
                          {previewMode === 'expanded' ? (
                            <Minimize2 className="w-3.5 h-3.5" />
                          ) : (
                            <Maximize2 className="w-3.5 h-3.5" />
                          )}
                        </button>
                      </div>
                    </div>

                    {/* Expanded match navigation */}
                    {previewMode === 'expanded' && preview && preview.matches.length > 0 && (
                      <div className="px-3.5 py-1.5 border-b border-[var(--border-subtle)] flex items-center justify-between text-[11.5px] text-[var(--text-secondary)]">
                        <span>
                          Match {activeMatchIndex + 1} of {preview.matches.length}
                        </span>
                        <div className="flex gap-1">
                          <button
                            type="button"
                            onClick={() =>
                              setActiveMatchIndex((i) => (i - 1 + preview.matches.length) % preview.matches.length)
                            }
                            className="p-0.5 rounded hover:bg-[var(--state-hover)]"
                          >
                            <ChevronUp className="w-3.5 h-3.5" />
                          </button>
                          <button
                            type="button"
                            onClick={() =>
                              setActiveMatchIndex((i) => (i + 1) % preview.matches.length)
                            }
                            className="p-0.5 rounded hover:bg-[var(--state-hover)]"
                          >
                            <ChevronDown className="w-3.5 h-3.5" />
                          </button>
                        </div>
                      </div>
                    )}

                    {/* Safe Read-Only Preview Body */}
                    <div className="flex-1 overflow-y-auto p-3.5 text-[12px] leading-relaxed text-[var(--text-secondary)] select-text">
                      {!preview ? (
                        <div>Loading preview...</div>
                      ) : preview.previewKind === 'text' && previewTextSlices ? (
                        <pre className="whitespace-pre-wrap break-words font-sans text-[12.5px] text-[var(--text-primary)]">
                          {previewTextSlices.map((s, idx) =>
                            s.isMatch ? (
                              <mark
                                key={idx}
                                className={`rounded-[3px] px-0.5 ${
                                  s.isActive
                                    ? 'bg-[var(--accent-primary)] text-white'
                                    : 'bg-[var(--accent-subtle)] text-[var(--text-primary)]'
                                }`}
                              >
                                {s.text}
                              </mark>
                            ) : (
                              <span key={idx}>{s.text}</span>
                            )
                          )}
                        </pre>
                      ) : (
                        <div className="space-y-2">
                          <div className="text-[var(--text-primary)] font-medium">Preview unavailable</div>
                          <div>{preview.fallbackReason ?? 'Unsupported format.'}</div>
                        </div>
                      )}
                      {preview?.truncated && (
                        <div className="mt-2 text-[11px] text-[var(--text-tertiary)]">
                          Preview truncated for performance. Open original to read the full document.
                        </div>
                      )}
                    </div>

                    {/* Properties & Actions Footer */}
                    <div className="px-3.5 py-2 border-t border-[var(--border-subtle)] space-y-2">
                      <div className="text-[11px] text-[var(--text-tertiary)] flex justify-between">
                        <span>{selectedItem.isDirectory ? 'Folder' : formatBytes(selectedItem.sizeBytes)}</span>
                        <span>{selectedItem.contentStatus}</span>
                      </div>
                      <div className="flex items-center gap-1.5">
                        <button
                          type="button"
                          onClick={() => void openResult(selectedItem, false)}
                          className="flex-1 px-2.5 py-1.5 rounded-lg bg-[var(--accent-primary)] text-white text-[12px] font-medium flex items-center justify-center gap-1.5 hover:opacity-90"
                        >
                          <ExternalLink className="w-3.5 h-3.5" />
                          Open
                        </button>
                        <button
                          type="button"
                          title="Open containing folder (Shift+Enter)"
                          onClick={() => void openResult(selectedItem, true)}
                          className="p-1.5 rounded-lg border border-[var(--border-subtle)] hover:bg-[var(--state-hover)]"
                        >
                          <FolderOpen className="w-3.5 h-3.5" />
                        </button>
                        <button
                          type="button"
                          title="Copy path (Ctrl+Shift+C)"
                          onClick={() => void copyPath(selectedItem)}
                          className="p-1.5 rounded-lg border border-[var(--border-subtle)] hover:bg-[var(--state-hover)]"
                        >
                          <Copy className="w-3.5 h-3.5" />
                        </button>
                      </div>
                    </div>
                  </div>
                )}
              </motion.div>
            ) : (
              <div className="px-5 py-3 space-y-2.5">
                {recentSearches.length > 0 ? (
                  <div className="space-y-1.5">
                    <div className="text-[11px] font-semibold uppercase tracking-wider text-[var(--text-tertiary)] flex items-center gap-1.5">
                      <History className="w-3.5 h-3.5" />
                      Recent Searches
                    </div>
                    <div className="flex flex-wrap gap-1.5">
                      {recentSearches.slice(0, 6).map((r) => (
                        <button
                          key={r.id}
                          type="button"
                          onClick={() => {
                            handleQueryChange(r.query);
                            inputRef.current?.focus();
                          }}
                          className="px-2.5 py-1 rounded-md bg-[var(--bg-elevated)] text-[12px] text-[var(--text-primary)] hover:bg-[var(--accent-subtle)] transition-colors"
                        >
                          {r.query}
                        </button>
                      ))}
                    </div>
                  </div>
                ) : (
                  <div className="flex items-center justify-between text-[12px] text-[var(--text-secondary)]">
                    <div className="flex items-center gap-2">
                      <span>Try filters:</span>
                      {['type:pdf', 'type:code', 'modified:7d', 'is:favorite'].map((hint) => (
                        <button
                          key={hint}
                          type="button"
                          onClick={() => {
                            handleQueryChange(hint);
                            inputRef.current?.focus();
                          }}
                          className="px-2 py-0.5 rounded-md bg-[var(--bg-elevated)] text-[var(--text-primary)] hover:bg-[var(--accent-subtle)]"
                        >
                          {hint}
                        </button>
                      ))}
                    </div>
                  </div>
                )}
              </div>
            )}
          </AnimatePresence>

          {/* Footer Status & Key Hints */}
          <div className="px-5 py-2 border-t border-[var(--border-subtle)] flex items-center justify-between text-[11.5px] text-[var(--text-secondary)]">
            <div className="flex items-center gap-2.5">
              <span>{toast ?? (showResults ? `${totalMatched} matched${searchDurationMs !== null ? ` · ${searchDurationMs} ms` : ''}` : hotkeyLabel)}</span>
              {indexingState !== 'idle' && (
                <span className="text-[var(--accent-primary)]">· Indexing ({indexingState})</span>
              )}
            </div>
            <div className="flex items-center gap-3">
              <span>↵ Open</span>
              <span>Shift+↵ Folder</span>
              <span>Ctrl+P Preview</span>
              <span>Esc Close</span>
            </div>
          </div>
        </motion.div>
      </div>
    </MotionConfig>
  );
}
