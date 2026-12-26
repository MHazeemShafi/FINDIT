import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { AnimatePresence, motion } from 'motion/react';
import { History } from 'lucide-react';
import { bridge, type HandshakeData, type ThemePreference } from '../bridge/client';
import { ThemeProvider, useTheme } from './spotlight/ThemeProvider';
import { SpotlightWindow } from './spotlight/SpotlightWindow';
import { SpotlightSearchBar } from './spotlight/SpotlightSearchBar';
import { SearchResults } from './spotlight/SearchResults';
import { type SearchResultItemData } from './spotlight/SearchResultItem';
import { CompactPreview, type PreviewData } from './spotlight/CompactPreview';
import { ExpandedPreview } from './spotlight/ExpandedPreview';
import { SettingsPanel } from './spotlight/SettingsPanel';

interface SearchResultPayload {
  queryId: number;
  results: SearchResultItemData[];
  totalMatched: number;
  durationMs: number;
  parseHint: string | null;
}

interface RecentSearchRecord {
  id: number;
  query: string;
  lastUsedUtc: number;
}

function SpotlightShell() {
  const { setThemeMode, setSystemDark } = useTheme();

  const [query, setQuery] = useState('');
  const [results, setResults] = useState<SearchResultItemData[]>([]);
  const [totalMatched, setTotalMatched] = useState(0);
  const [searchDurationMs, setSearchDurationMs] = useState<number | null>(null);
  const [parseHint, setParseHint] = useState<string | null>(null);
  const [isSearching, setIsSearching] = useState(false);
  const [selectedIndex, setSelectedIndex] = useState(0);

  const [recentSearches, setRecentSearches] = useState<RecentSearchRecord[]>([]);
  const [previewMode, setPreviewMode] = useState<'none' | 'compact' | 'expanded'>('compact');
  const [preview, setPreview] = useState<PreviewData | null>(null);
  const [activeMatchIndex, setActiveMatchIndex] = useState(0);
  const [filterOpen, setFilterOpen] = useState(false);
  const [settingsOpen, setSettingsOpen] = useState(false);
  const [toast, setToast] = useState<string | null>(null);
  const [indexingState, setIndexingState] = useState<string>('idle');

  const [reducedMotion, setReducedMotion] = useState(false);
  const [startWithWindows, setStartWithWindows] = useState(false);
  const [ttlMinutes, setTtlMinutes] = useState(5);
  const [resultLimit, setResultLimit] = useState(50);
  const [debounceMs, setDebounceMs] = useState(75);
  const [saveHistory, setSaveHistory] = useState(true);
  const [hotkeyLabel, setHotkeyLabel] = useState('Alt + Space');

  const inputRef = useRef<HTMLInputElement>(null);
  const containerRef = useRef<HTMLDivElement>(null);
  const lastQueryUpdatedAtRef = useRef<number>(Date.now());
  const queryRef = useRef('');
  queryRef.current = query;
  const latestQueryIdRef = useRef(0);

  // Order displayed items the same way SearchResults groups them (Top Hit first, then category order)
  const orderedResults = useMemo(() => {
    if (results.length <= 1) return results;
    const order = ['Folders', 'Documents', 'Code', 'Text', 'Images', 'Files'];
    const buckets = new Map<string, SearchResultItemData[]>();
    for (let i = 1; i < results.length; i++) {
      const r = results[i];
      const lbl = r.isDirectory
        ? 'Folders'
        : r.category === 'document'
          ? 'Documents'
          : r.category === 'code'
            ? 'Code'
            : r.category === 'text'
              ? 'Text'
              : r.category === 'image'
                ? 'Images'
                : 'Files';
      const list = buckets.get(lbl) ?? [];
      list.push(r);
      buckets.set(lbl, list);
    }
    const flat: SearchResultItemData[] = [results[0]];
    for (const lbl of order) {
      const items = buckets.get(lbl);
      if (items) flat.push(...items);
    }
    return flat;
  }, [results]);

  const selectedItem = orderedResults[selectedIndex] ?? null;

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

  // Resize native WPF window smoothly to match Spotlight content
  useEffect(() => {
    const el = containerRef.current;
    if (!el) return;
    const targetWidth =
      orderedResults.length > 0 && previewMode !== 'none'
        ? previewMode === 'expanded'
          ? 940
          : 820
        : 680;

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
  }, [orderedResults.length, query, previewMode, recentSearches.length, settingsOpen]);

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
        // cancelled or transient error
      } finally {
        if (qId === latestQueryIdRef.current) {
          setIsSearching(false);
        }
      }
    }, debounceMs);

    return () => clearTimeout(timer);
  }, [query, resultLimit, debounceMs]);

  // Load preview for active selection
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
      .request<PreviewData>('preview.load', {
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
      setSettingsOpen(false);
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
      if (typeof s.startWithWindows === 'boolean') setStartWithWindows(s.startWithWindows);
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
      .request<HandshakeData>('app.handshake', { clientVersion: '0.5.0-beta.1' })
      .then((data) => {
        setThemeMode(data.settings.theme);
        setReducedMotion(data.settings.reducedMotion);
        setStartWithWindows(data.settings.startWithWindows);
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
  }, [ttlMinutes, loadRecentSearches, setThemeMode, setSystemDark]);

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

  const openResult = async (item: SearchResultItemData, folderOnly: boolean) => {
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

  const toggleFavorite = async (item: SearchResultItemData) => {
    const next = !item.isFavorite;
    setResults((prev) =>
      prev.map((r) => (r.fileId === item.fileId ? { ...r, isFavorite: next } : r))
    );
    await bridge.request('favorite.toggle', { fileId: item.fileId, isFavorite: next }).catch(() => {});
    showToast(next ? 'Added to Favorites' : 'Removed from Favorites');
  };

  const copyPath = async (item: SearchResultItemData) => {
    await bridge.request('file.copyPath', { fileId: item.fileId }).catch(() => {});
    showToast('Path copied');
  };

  const handleKeyDown = (e: React.KeyboardEvent<HTMLInputElement>) => {
    if (e.key === 'ArrowDown' && orderedResults.length > 0) {
      e.preventDefault();
      setSelectedIndex((i) => Math.min(i + 1, orderedResults.length - 1));
    } else if (e.key === 'ArrowUp' && orderedResults.length > 0) {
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
      } else if (settingsOpen) {
        setSettingsOpen(false);
      } else if (previewMode === 'expanded') {
        setPreviewMode('compact');
      } else if (query.length > 0) {
        setQuery('');
      } else {
        void bridge.request('window.hideFloating').catch(() => {});
      }
    }
  };

  const showResults = query.trim().length > 0;

  return (
    <SpotlightWindow containerRef={containerRef} reducedMotion={reducedMotion}>
      <SpotlightSearchBar
        inputRef={inputRef}
        query={query}
        onQueryChange={handleQueryChange}
        onKeyDown={handleKeyDown}
        filterOpen={filterOpen}
        onFilterOpenChange={setFilterOpen}
        onAppendFilter={appendFilterToken}
        onToggleSettings={() => setSettingsOpen((o) => !o)}
      />

      {parseHint && (
        <div className="px-4 py-1 text-[11.5px] text-[var(--status-warning)] border-t border-[var(--border-subtle)]">
          {parseHint}
        </div>
      )}

      <AnimatePresence initial={false}>
        {showResults ? (
          <motion.div
            key="spotlight-results"
            initial={{ opacity: 0 }}
            animate={{ opacity: 1 }}
            exit={{ opacity: 0 }}
            transition={{ duration: 0.12 }}
            className="flex max-h-[440px] border-t border-[var(--border-subtle)]"
          >
            <div className="flex-1 min-w-0 overflow-y-auto">
              <SearchResults
                results={results}
                selectedFileId={selectedItem?.fileId ?? null}
                isSearching={isSearching}
                query={query}
                onSelectFileId={(id) => {
                  const idx = orderedResults.findIndex((r) => r.fileId === id);
                  if (idx >= 0) setSelectedIndex(idx);
                }}
                onOpenItem={(item) => void openResult(item, false)}
                onToggleFavorite={(item) => void toggleFavorite(item)}
              />
            </div>

            {previewMode === 'compact' && selectedItem && (
              <CompactPreview
                item={selectedItem}
                preview={preview}
                onExpand={() => setPreviewMode('expanded')}
                onOpen={() => void openResult(selectedItem, false)}
                onOpenFolder={() => void openResult(selectedItem, true)}
                onCopyPath={() => void copyPath(selectedItem)}
                onToggleFavorite={() => void toggleFavorite(selectedItem)}
              />
            )}

            {previewMode === 'expanded' && selectedItem && (
              <ExpandedPreview
                item={selectedItem}
                preview={preview}
                activeMatchIndex={activeMatchIndex}
                onPrevMatch={() =>
                  preview &&
                  preview.matches.length > 0 &&
                  setActiveMatchIndex((i) => (i - 1 + preview.matches.length) % preview.matches.length)
                }
                onNextMatch={() =>
                  preview &&
                  preview.matches.length > 0 &&
                  setActiveMatchIndex((i) => (i + 1) % preview.matches.length)
                }
                onCollapse={() => setPreviewMode('compact')}
                onOpen={() => void openResult(selectedItem, false)}
                onOpenFolder={() => void openResult(selectedItem, true)}
                onCopyPath={() => void copyPath(selectedItem)}
                onToggleFavorite={() => void toggleFavorite(selectedItem)}
              />
            )}
          </motion.div>
        ) : recentSearches.length > 0 ? (
          <div className="px-4 py-2 border-t border-[var(--border-subtle)] flex items-center gap-2 overflow-x-auto">
            <History className="w-3.5 h-3.5 text-[var(--text-tertiary)] shrink-0" />
            {recentSearches.slice(0, 5).map((r) => (
              <button
                key={r.id}
                type="button"
                onClick={() => {
                  handleQueryChange(r.query);
                  inputRef.current?.focus();
                }}
                className="px-2 py-0.5 rounded-md bg-[var(--selection-bg)] text-[11.5px] text-[var(--text-secondary)] hover:text-[var(--text-primary)] whitespace-nowrap transition-colors"
              >
                {r.query}
              </button>
            ))}
          </div>
        ) : null}
      </AnimatePresence>

      {settingsOpen && (
        <SettingsPanel
          hotkeyLabel={hotkeyLabel}
          startWithWindows={startWithWindows}
          onThemeChange={(mode) => {
            setThemeMode(mode);
            void bridge.request('settings.update', { theme: mode }).catch(() => {});
          }}
          onToggleStartup={(enabled) => {
            setStartWithWindows(enabled);
            void bridge
              .request('settings.update', { startWithWindows: enabled, stayInTray: enabled })
              .catch(() => {});
          }}
          onOpenFullApp={() => {
            setSettingsOpen(false);
            void bridge.request('window.openMain', { route: 'locations' }).catch(() => {});
          }}
          onClose={() => setSettingsOpen(false)}
        />
      )}

      {(showResults || toast || indexingState !== 'idle') && (
        <div className="px-4 py-1.5 border-t border-[var(--border-subtle)] flex items-center justify-between text-[11px] text-[var(--text-tertiary)]">
          <span>
            {toast ??
              (showResults
                ? `${totalMatched} found${searchDurationMs !== null ? ` · ${searchDurationMs} ms` : ''}`
                : hotkeyLabel)}
            {indexingState !== 'idle' ? ` · Indexing (${indexingState})` : ''}
          </span>
          <div className="flex items-center gap-3">
            <span>↵ Open</span>
            <span>Ctrl+P Preview</span>
            <span>Esc Close</span>
          </div>
        </div>
      )}
    </SpotlightWindow>
  );
}

export function FloatingSearchApp() {
  return (
    <ThemeProvider>
      <SpotlightShell />
    </ThemeProvider>
  );
}
