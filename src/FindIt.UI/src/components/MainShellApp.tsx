import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { useVirtualizer } from '@tanstack/react-virtual';
import * as Dialog from '@radix-ui/react-dialog';
import * as Switch from '@radix-ui/react-switch';
import {
  Activity,
  AlertTriangle,
  CheckCircle2,
  Copy,
  Database,
  Download,
  ExternalLink,
  Files,
  FolderKanban,
  FolderOpen,
  FolderPlus,
  HardDrive,
  History,
  Home,
  Info,
  Keyboard,
  Monitor,
  Moon,
  Pause,
  Play,
  RefreshCw,
  RotateCcw,
  Search,
  Settings,
  Shield,
  Sliders,
  Square,
  Star,
  Sun,
  Trash2
} from 'lucide-react';
import {
  bridge,
  type AppSettings,
  type HandshakeData,
  type HotkeyConfig,
  type HotkeyStatus,
  type ThemePreference
} from '../bridge/client';
import { OnboardingWizard } from './OnboardingWizard';

type RouteId =
  | 'home'
  | 'recent'
  | 'favorites'
  | 'locations'
  | 'files'
  | 'activity'
  | 'settings'
  | 'about';

interface IndexedLocation {
  id: number;
  rootPath: string;
  displayName: string;
  isFullDrive: boolean;
  status: string;
  lastScanStartedAt: string | null;
  lastScanCompletedAt: string | null;
  lastError: string | null;
  fileCount: number;
}

interface IndexedFileRow {
  id: number;
  displayPath: string;
  parentPath: string;
  fileName: string;
  extension: string;
  category: string;
  isDirectory: boolean;
  sizeBytes: number;
  createdUtc: number | null;
  modifiedUtc: number;
  contentStatus: string;
}

interface IndexingEvent {
  id: number;
  severity: string;
  code: string;
  message: string;
  createdAt: string;
}

interface IndexingJob {
  id: number;
  locationId: number | null;
  jobType: string;
  state: string;
  discoveredCount: number;
  processedCount: number;
  skippedCount: number;
  errorCount: number;
  startedAt: string;
  finishedAt: string | null;
}

interface IndexingStatus {
  state: string;
  activeLocationId: number | null;
  activeLocationName: string | null;
  discovered: number;
  processed: number;
  skipped: number;
  errors: number;
}

interface HomeStats {
  totalIndexedFiles: number;
  indexedLocationsCount: number;
  contentIndexedFiles: number;
  pendingExtractionFiles: number;
  failedExtractionFiles: number;
  indexingState: string;
  lastScanCompletedAt: string | null;
  recentEvents: IndexingEvent[];
}

interface StorageInfo {
  dataDirectory: string;
  databasePath: string;
  databaseBytes: number;
  isPortable: boolean;
}

const DEFAULT_SETTINGS: AppSettings = {
  startWithWindows: false,
  stayInTray: true,
  startMinimized: false,
  showNotifications: true,
  notifyOnIndexingComplete: false,
  floatingQueryTtlMinutes: 5,
  theme: 'system',
  reducedMotion: false,
  defaultPreviewMode: 'compact',
  resultLimit: 50,
  searchDebounceMs: 75,
  enableFuzzyMatching: true,
  enableContentSearch: true,
  saveSearchHistory: true,
  backgroundIndexingEnabled: true,
  extractionConcurrency: 2,
  reconciliationIntervalHours: 6,
  maxExtractFileSizeMb: 50,
  excludedExtensions: 'tmp,log,bak,exe,dll,iso',
  excludedFolders: 'node_modules,.git,bin,obj,__pycache__,.venv',
  includePathsInDiagnostics: false,
  hotkey: { modifiers: 0x0001, virtualKey: 0x20, displayText: 'Alt + Space' },
  onboardingCompleted: true
};

const HOTKEY_PRESETS: HotkeyConfig[] = [
  { modifiers: 0x0001, virtualKey: 0x20, displayText: 'Alt + Space' },
  { modifiers: 0x0002, virtualKey: 0x20, displayText: 'Ctrl + Space' },
  { modifiers: 0x0003, virtualKey: 0x46, displayText: 'Ctrl + Alt + F' },
  { modifiers: 0x0005, virtualKey: 0x20, displayText: 'Alt + Shift + Space' }
];

function formatBytes(bytes: number): string {
  if (bytes <= 0) return '0 B';
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  if (bytes < 1024 * 1024 * 1024) return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
  return `${(bytes / (1024 * 1024 * 1024)).toFixed(2)} GB`;
}

function formatDate(msOrIso: number | string | null): string {
  if (!msOrIso) return 'Never';
  const d = typeof msOrIso === 'number' ? new Date(msOrIso) : new Date(msOrIso);
  return Number.isNaN(d.getTime()) ? 'Unknown' : d.toLocaleString();
}

export function MainShellApp() {
  const [route, setRoute] = useState<RouteId>('home');
  const [settings, setSettings] = useState<AppSettings>(DEFAULT_SETTINGS);
  const [hotkeyStatus, setHotkeyStatus] = useState<HotkeyStatus>({
    isRegistered: true,
    displayText: 'Alt + Space',
    errorMessage: null
  });
  const [systemDark, setSystemDark] = useState(
    () => window.matchMedia('(prefers-color-scheme: dark)').matches
  );
  const [appVersion, setAppVersion] = useState('0.5.0-beta.1');
  const [isPortable, setIsPortable] = useState(false);
  const [hotkeyFeedback, setHotkeyFeedback] = useState<string | null>(null);
  const [statusBanner, setStatusBanner] = useState<string | null>(null);

  const [homeStats, setHomeStats] = useState<HomeStats>({
    totalIndexedFiles: 0,
    indexedLocationsCount: 0,
    contentIndexedFiles: 0,
    pendingExtractionFiles: 0,
    failedExtractionFiles: 0,
    indexingState: 'idle',
    lastScanCompletedAt: null,
    recentEvents: []
  });
  const [locations, setLocations] = useState<IndexedLocation[]>([]);
  const [indexingStatus, setIndexingStatus] = useState<IndexingStatus>({
    state: 'idle',
    activeLocationId: null,
    activeLocationName: null,
    discovered: 0,
    processed: 0,
    skipped: 0,
    errors: 0
  });
  const [jobs, setJobs] = useState<IndexingJob[]>([]);
  const [events, setEvents] = useState<IndexingEvent[]>([]);
  const [recentSearches, setRecentSearches] = useState<{ id: number; query: string; lastUsedUtc: number }[]>([]);
  const [favorites, setFavorites] = useState<IndexedFileRow[]>([]);
  const [storageInfo, setStorageInfo] = useState<StorageInfo | null>(null);

  const [favFilter, setFavFilter] = useState('');
  const [confirmModal, setConfirmModal] = useState<{
    title: string;
    description: string;
    confirmLabel: string;
    onConfirm: () => Promise<void>;
  } | null>(null);

  const effectiveTheme =
    settings.theme === 'system' ? (systemDark ? 'dark' : 'light') : settings.theme;

  useEffect(() => {
    document.documentElement.setAttribute('data-theme', effectiveTheme);
  }, [effectiveTheme]);

  useEffect(() => {
    const mq = window.matchMedia('(prefers-color-scheme: dark)');
    const onChange = (e: MediaQueryListEvent) => setSystemDark(e.matches);
    mq.addEventListener('change', onChange);
    return () => mq.removeEventListener('change', onChange);
  }, []);

  const refreshData = useCallback(async () => {
    try {
      const [stats, locs, status, jobList, evts, recents, favs, storage] = await Promise.all([
        bridge.request<HomeStats>('home.stats'),
        bridge.request<IndexedLocation[]>('locations.list'),
        bridge.request<IndexingStatus>('indexing.status'),
        bridge.request<IndexingJob[]>('indexing.jobs'),
        bridge.request<IndexingEvent[]>('indexing.events'),
        bridge.request<{ id: number; query: string; lastUsedUtc: number }[]>('history.list'),
        bridge.request<IndexedFileRow[]>('favorite.list'),
        bridge.request<StorageInfo>('storage.info')
      ]);
      setHomeStats(stats);
      setLocations(locs);
      setIndexingStatus(status);
      setJobs(jobList);
      setEvents(evts);
      setRecentSearches(recents);
      setFavorites(favs);
      setStorageInfo(storage);
    } catch {
      // ignore during handshake
    }
  }, []);

  useEffect(() => {
    const unsubNav = bridge.on('main.navigate', (raw) => {
      const p = raw as { route?: RouteId };
      if (p?.route) setRoute(p.route);
    });

    const unsubSettings = bridge.on('settings.changed', (raw) => {
      const s = raw as AppSettings & { systemDark?: boolean; hotkeyStatus?: HotkeyStatus };
      if (s?.theme) setSettings(s);
      if (typeof s?.systemDark === 'boolean') setSystemDark(s.systemDark);
      if (s?.hotkeyStatus) setHotkeyStatus(s.hotkeyStatus);
    });

    const unsubProgress = bridge.on('indexing.progress', (raw) => {
      const st = raw as IndexingStatus;
      if (!st) return;
      setIndexingStatus(st);
      if (st.state === 'completed' || st.state === 'idle' || st.state === 'cancelled') {
        void refreshData();
      }
    });

    void bridge
      .request<HandshakeData>('app.handshake', { clientVersion: '0.5.0-beta.1' })
      .then((data) => {
        setAppVersion(data.appVersion);
        setIsPortable(data.isPortable);
        setSettings(data.settings);
        setSystemDark(data.systemDark);
        setHotkeyStatus(data.hotkeyStatus);
        return bridge.request('ui.ready', {});
      })
      .then(() => refreshData())
      .catch(() => {});

    return () => {
      unsubNav();
      unsubSettings();
      unsubProgress();
    };
  }, [refreshData]);

  useEffect(() => {
    void refreshData();
  }, [route, refreshData]);

  const updateSettings = async (patch: Partial<AppSettings>) => {
    const next = { ...settings, ...patch };
    setSettings(next);
    try {
      const updated = await bridge.request<{ settings: AppSettings; hotkeyStatus: HotkeyStatus }>(
        'settings.update',
        patch
      );
      setSettings(updated.settings);
      setHotkeyStatus(updated.hotkeyStatus);
    } catch (err) {
      setStatusBanner(err instanceof Error ? err.message : 'Failed to update settings.');
    }
  };

  const filteredFavorites = useMemo(() => {
    const q = favFilter.trim().toLowerCase();
    if (!q) return favorites;
    return favorites.filter(
      (f) => f.fileName.toLowerCase().includes(q) || f.displayPath.toLowerCase().includes(q)
    );
  }, [favorites, favFilter]);

  if (!settings.onboardingCompleted) {
    return (
      <OnboardingWizard
        settings={settings}
        hotkeyStatus={hotkeyStatus}
        onSettingsPatch={updateSettings}
        onComplete={() => {
          setSettings((s) => ({ ...s, onboardingCompleted: true }));
          void refreshData();
        }}
      />
    );
  }

  const handleAddFolder = async (isFullDrive: boolean) => {
    setStatusBanner(null);
    try {
      const res = await bridge.request<{ path: string | null }>('locations.pickFolder');
      if (!res.path) return;
      await bridge.request('locations.add', { path: res.path, isFullDrive });
      await refreshData();
    } catch (err) {
      setStatusBanner(err instanceof Error ? err.message : 'Could not add folder.');
    }
  };

  const applyHotkeyPreset = async (preset: HotkeyConfig) => {
    setHotkeyFeedback(null);
    try {
      const test = await bridge.request<HotkeyStatus>('hotkey.test', preset);
      if (!test.isRegistered) {
        setHotkeyFeedback(test.errorMessage ?? 'Shortcut conflict detected.');
        return;
      }
      await updateSettings({ hotkey: preset });
      setHotkeyFeedback(`Active global shortcut updated to ${preset.displayText}.`);
    } catch (err) {
      setHotkeyFeedback(err instanceof Error ? err.message : 'Shortcut test failed.');
    }
  };

  const navGroups: { label: string; items: { id: RouteId; label: string; icon: React.ReactNode }[] }[] = [
    {
      label: 'Search',
      items: [
        { id: 'home', label: 'Home', icon: <Home className="w-4 h-4" /> },
        { id: 'recent', label: 'Recent Searches', icon: <History className="w-4 h-4" /> },
        { id: 'favorites', label: 'Favorites', icon: <Star className="w-4 h-4" /> }
      ]
    },
    {
      label: 'Library',
      items: [
        { id: 'locations', label: 'Indexed Locations', icon: <FolderKanban className="w-4 h-4" /> },
        { id: 'files', label: 'Indexed Files', icon: <Files className="w-4 h-4" /> },
        { id: 'activity', label: 'Indexing Activity', icon: <Activity className="w-4 h-4" /> }
      ]
    },
    {
      label: 'Application',
      items: [
        { id: 'settings', label: 'Settings', icon: <Settings className="w-4 h-4" /> },
        { id: 'about', label: 'About FindIt', icon: <Info className="w-4 h-4" /> }
      ]
    }
  ];

  return (
    <div className="w-full h-full flex bg-[var(--bg-main)] text-[var(--text-primary)]">
      {/* Sidebar */}
      <aside className="w-[236px] shrink-0 bg-[var(--bg-surface)] border-r border-[var(--border-subtle)] flex flex-col justify-between p-3">
        <div className="space-y-5">
          <div className="px-2.5 pt-1 flex items-center gap-2.5">
            <div className="w-7 h-7 rounded-lg bg-[var(--accent-primary)] flex items-center justify-center text-white">
              <Search className="w-4 h-4" />
            </div>
            <div>
              <div className="text-[14px] font-semibold leading-tight">FindIt</div>
              <div className="text-[11px] text-[var(--text-secondary)]">
                {isPortable ? 'Portable Edition' : `v${appVersion}`}
              </div>
            </div>
          </div>

          <button
            type="button"
            onClick={() => void bridge.request('window.openMain', { action: 'showFloating' }).catch(() => {})}
            className="w-full px-3 py-2 rounded-lg bg-[var(--accent-subtle)] text-[var(--accent-primary)] hover:opacity-90 flex items-center justify-between text-[13px] font-medium transition-opacity"
          >
            <span className="flex items-center gap-2">
              <Search className="w-3.5 h-3.5" />
              Quick Search
            </span>
            <span className="text-[11px] opacity-85">{hotkeyStatus.displayText}</span>
          </button>

          <nav aria-label="Main navigation" className="space-y-4">
            {navGroups.map((group) => (
              <div key={group.label}>
                <div className="px-2.5 pb-1 text-[11px] font-semibold uppercase tracking-wider text-[var(--text-tertiary)]">
                  {group.label}
                </div>
                <div className="space-y-0.5">
                  {group.items.map((item) => {
                    const active = route === item.id;
                    return (
                      <button
                        key={item.id}
                        type="button"
                        onClick={() => setRoute(item.id)}
                        aria-current={active ? 'page' : undefined}
                        className={`w-full px-2.5 py-2 rounded-lg flex items-center gap-2.5 text-[13.5px] transition-colors ${
                          active
                            ? 'bg-[var(--accent-subtle)] text-[var(--accent-primary)] font-medium'
                            : 'text-[var(--text-secondary)] hover:text-[var(--text-primary)] hover:bg-[var(--state-hover)]'
                        }`}
                      >
                        {item.icon}
                        <span>{item.label}</span>
                      </button>
                    );
                  })}
                </div>
              </div>
            ))}
          </nav>
        </div>

        <div className="px-2.5 py-2 rounded-lg bg-[var(--bg-elevated)] text-[11.5px] text-[var(--text-secondary)]">
          {hotkeyStatus.isRegistered ? (
            <span className="flex items-center gap-1.5 text-[var(--status-success)]">
              <CheckCircle2 className="w-3.5 h-3.5 shrink-0" />
              {hotkeyStatus.displayText} active
            </span>
          ) : (
            <span className="flex items-center gap-1.5 text-[var(--status-warning)]">
              <AlertTriangle className="w-3.5 h-3.5 shrink-0" />
              Shortcut conflict
            </span>
          )}
        </div>
      </aside>

      {/* Main Content */}
      <main className="flex-1 overflow-y-auto p-8">
        <div className="max-w-[980px] mx-auto space-y-6">
          {statusBanner && (
            <div className="p-3 rounded-xl bg-[var(--bg-elevated)] border border-[var(--border-subtle)] text-[13px] flex items-center justify-between">
              <span>{statusBanner}</span>
              <button type="button" onClick={() => setStatusBanner(null)} className="text-[12px] text-[var(--text-secondary)]">
                Dismiss
              </button>
            </div>
          )}

          {route === 'home' && (
            <>
              <header className="flex items-center justify-between">
                <div>
                  <h1 className="text-[22px] font-semibold">Home</h1>
                  <p className="text-[13.5px] text-[var(--text-secondary)] mt-1">
                    Local search & indexing overview.
                  </p>
                </div>
                <div className="flex gap-2">
                  <button
                    type="button"
                    onClick={() => void bridge.request('window.openMain', { action: 'showFloating' })}
                    className="px-3.5 py-2 rounded-lg bg-[var(--accent-primary)] text-white text-[13px] font-medium hover:opacity-90 flex items-center gap-2"
                  >
                    <Search className="w-4 h-4" />
                    Open Quick Search
                  </button>
                  <button
                    type="button"
                    onClick={() => setRoute('locations')}
                    className="px-3.5 py-2 rounded-lg border border-[var(--border-subtle)] text-[13px] hover:bg-[var(--state-hover)] flex items-center gap-2"
                  >
                    <FolderPlus className="w-4 h-4" />
                    Add Folder
                  </button>
                </div>
              </header>

              <div className="grid grid-cols-3 gap-4">
                <StatCard title="Total Indexed Files" value={homeStats.totalIndexedFiles.toLocaleString()} subtitle={`${homeStats.indexedLocationsCount} location(s)`} />
                <StatCard title="Content Indexed" value={homeStats.contentIndexedFiles.toLocaleString()} subtitle={`${homeStats.pendingExtractionFiles} pending · ${homeStats.failedExtractionFiles} failed`} />
                <StatCard title="Indexing Status" value={indexingStatus.state} subtitle={`Last scan: ${formatDate(homeStats.lastScanCompletedAt)}`} />
              </div>

              <div className="grid grid-cols-2 gap-4">
                <section className="p-5 rounded-xl bg-[var(--bg-surface)] border border-[var(--border-subtle)] space-y-3">
                  <h2 className="text-[15px] font-semibold">Recent Searches</h2>
                  {recentSearches.length === 0 ? (
                    <p className="text-[13px] text-[var(--text-secondary)]">No recent searches yet.</p>
                  ) : (
                    <div className="flex flex-wrap gap-2">
                      {recentSearches.slice(0, 8).map((r) => (
                        <button
                          key={r.id}
                          type="button"
                          onClick={() => void bridge.request('window.openMain', { action: 'showFloating' })}
                          className="px-2.5 py-1 rounded-lg bg-[var(--bg-elevated)] text-[12.5px] hover:bg-[var(--accent-subtle)]"
                        >
                          {r.query}
                        </button>
                      ))}
                    </div>
                  )}
                </section>

                <section className="p-5 rounded-xl bg-[var(--bg-surface)] border border-[var(--border-subtle)] space-y-3">
                  <h2 className="text-[15px] font-semibold">Recent Indexing Activity</h2>
                  {homeStats.recentEvents.length === 0 ? (
                    <p className="text-[13px] text-[var(--text-secondary)]">No activity logged yet.</p>
                  ) : (
                    <ul className="space-y-1.5 text-[12.5px]">
                      {homeStats.recentEvents.slice(0, 5).map((ev) => (
                        <li key={ev.id} className="truncate text-[var(--text-secondary)]">
                          {ev.message}
                        </li>
                      ))}
                    </ul>
                  )}
                </section>
              </div>
            </>
          )}

          {route === 'locations' && (
            <>
              <header className="flex items-center justify-between">
                <div>
                  <h1 className="text-[22px] font-semibold">Indexed Locations</h1>
                  <p className="text-[13.5px] text-[var(--text-secondary)] mt-1">
                    Only folders you explicitly choose are indexed. Removing a location never deletes files on disk.
                  </p>
                </div>
                <div className="flex gap-2">
                  <button
                    type="button"
                    onClick={() => void handleAddFolder(false)}
                    className="px-3.5 py-2 rounded-lg bg-[var(--accent-primary)] text-white text-[13px] font-medium hover:opacity-90 flex items-center gap-2"
                  >
                    <FolderPlus className="w-4 h-4" />
                    Add Folder
                  </button>
                  <button
                    type="button"
                    onClick={() => void handleAddFolder(true)}
                    className="px-3.5 py-2 rounded-lg border border-[var(--border-subtle)] text-[13px] hover:bg-[var(--state-hover)] flex items-center gap-2"
                  >
                    <HardDrive className="w-4 h-4" />
                    Add Entire Drive
                  </button>
                </div>
              </header>

              {locations.length === 0 ? (
                <div className="p-8 rounded-xl bg-[var(--bg-surface)] border border-[var(--border-subtle)] text-center space-y-2">
                  <div className="text-[15px] font-medium">No locations indexed yet</div>
                  <p className="text-[13px] text-[var(--text-secondary)]">
                    Click &ldquo;Add Folder&rdquo; to select Documents, Downloads, or any local directory.
                  </p>
                </div>
              ) : (
                <div className="space-y-3">
                  {locations.map((loc) => (
                    <div
                      key={loc.id}
                      className="p-4 rounded-xl bg-[var(--bg-surface)] border border-[var(--border-subtle)] flex items-center justify-between gap-4"
                    >
                      <div className="min-w-0 flex-1">
                        <div className="flex items-center gap-2.5">
                          <span className="text-[15px] font-semibold truncate">{loc.displayName}</span>
                          <span className="px-2 py-0.5 rounded text-[11px] bg-[var(--bg-elevated)] text-[var(--text-secondary)] capitalize">
                            {loc.status}
                          </span>
                          {loc.isFullDrive && (
                            <span className="px-2 py-0.5 rounded text-[11px] bg-[var(--accent-subtle)] text-[var(--accent-primary)]">
                              Full Drive
                            </span>
                          )}
                        </div>
                        <div className="text-[12.5px] text-[var(--text-secondary)] truncate mt-0.5">{loc.rootPath}</div>
                        <div className="text-[12px] text-[var(--text-tertiary)] mt-1">
                          {loc.fileCount.toLocaleString()} items · Last scan: {formatDate(loc.lastScanCompletedAt)}
                        </div>
                        {loc.lastError && (
                          <div className="text-[12px] text-[var(--status-error)] mt-1">{loc.lastError}</div>
                        )}
                      </div>
                      <div className="flex items-center gap-1.5 shrink-0">
                        {loc.status === 'paused' ? (
                          <IconActionButton title="Resume" onClick={() => void bridge.request('locations.resume', { locationId: loc.id }).then(refreshData)} icon={<Play className="w-4 h-4" />} />
                        ) : (
                          <IconActionButton title="Pause" onClick={() => void bridge.request('locations.pause', { locationId: loc.id }).then(refreshData)} icon={<Pause className="w-4 h-4" />} />
                        )}
                        <IconActionButton title="Rescan" onClick={() => void bridge.request('locations.rescan', { locationId: loc.id }).then(refreshData)} icon={<RefreshCw className="w-4 h-4" />} />
                        <IconActionButton title="Rebuild index" onClick={() => void bridge.request('locations.rebuild', { locationId: loc.id }).then(refreshData)} icon={<RotateCcw className="w-4 h-4" />} />
                        <IconActionButton
                          title="Remove from index"
                          onClick={() =>
                            setConfirmModal({
                              title: `Remove "${loc.displayName}" from FindIt?`,
                              description:
                                'This removes local index records for this folder. Your original files on disk will NOT be modified or deleted.',
                              confirmLabel: 'Remove Location',
                              onConfirm: async () => {
                                await bridge.request('locations.remove', { locationId: loc.id });
                                await refreshData();
                              }
                            })
                          }
                          icon={<Trash2 className="w-4 h-4 text-[var(--status-error)]" />}
                        />
                      </div>
                    </div>
                  ))}
                </div>
              )}
            </>
          )}

          {route === 'files' && <RealIndexedFilesView locations={locations} />}

          {route === 'activity' && (
            <>
              <header className="flex items-center justify-between">
                <div>
                  <h1 className="text-[22px] font-semibold">Indexing Activity</h1>
                  <p className="text-[13.5px] text-[var(--text-secondary)] mt-1">
                    Real-time background discovery, content extraction, and job history.
                  </p>
                </div>
                <div className="flex gap-2">
                  {indexingStatus.state === 'paused' ? (
                    <button type="button" onClick={() => void bridge.request('indexing.resume').then(refreshData)} className="px-3 py-1.5 rounded-lg bg-[var(--accent-primary)] text-white text-[13px] flex items-center gap-1.5">
                      <Play className="w-3.5 h-3.5" /> Resume
                    </button>
                  ) : (
                    <button type="button" onClick={() => void bridge.request('indexing.pause').then(refreshData)} className="px-3 py-1.5 rounded-lg border border-[var(--border-subtle)] text-[13px] hover:bg-[var(--state-hover)] flex items-center gap-1.5">
                      <Pause className="w-3.5 h-3.5" /> Pause
                    </button>
                  )}
                  <button type="button" onClick={() => void bridge.request('indexing.cancel').then(refreshData)} className="px-3 py-1.5 rounded-lg border border-[var(--border-subtle)] text-[13px] hover:bg-[var(--state-hover)] flex items-center gap-1.5">
                    <Square className="w-3.5 h-3.5" /> Cancel
                  </button>
                  <button
                    type="button"
                    onClick={() =>
                      void bridge.request<{ requeued: number }>('indexing.retryFailed').then((r) => {
                        setStatusBanner(`Requeued ${r.requeued} failed document(s) for extraction.`);
                        void refreshData();
                      })
                    }
                    className="px-3 py-1.5 rounded-lg border border-[var(--border-subtle)] text-[13px] hover:bg-[var(--state-hover)]"
                  >
                    Retry Failed
                  </button>
                </div>
              </header>

              <div className="grid grid-cols-5 gap-3">
                <StatCard title="State" value={indexingStatus.state} subtitle={indexingStatus.activeLocationName ?? 'Ready'} />
                <StatCard title="Discovered" value={indexingStatus.discovered.toLocaleString()} subtitle="Files & folders" />
                <StatCard title="Processed" value={indexingStatus.processed.toLocaleString()} subtitle="Metadata saved" />
                <StatCard title="Content Indexed" value={homeStats.contentIndexedFiles.toLocaleString()} subtitle={`${homeStats.pendingExtractionFiles} pending`} />
                <StatCard title="Errors" value={homeStats.failedExtractionFiles.toLocaleString()} subtitle="Failed extraction" />
              </div>

              <section className="p-5 rounded-xl bg-[var(--bg-surface)] border border-[var(--border-subtle)] space-y-3">
                <div className="flex items-center justify-between">
                  <h2 className="text-[15px] font-semibold">Recent Jobs</h2>
                  {jobs.length > 0 && (
                    <button type="button" onClick={() => void bridge.request('indexing.clearCompleted').then(refreshData)} className="text-[12px] text-[var(--text-secondary)] hover:text-[var(--text-primary)]">
                      Clear Completed
                    </button>
                  )}
                </div>
                {jobs.length === 0 ? (
                  <p className="text-[13px] text-[var(--text-secondary)]">No indexing jobs recorded yet.</p>
                ) : (
                  <ul className="space-y-1.5 text-[12.5px]">
                    {jobs.slice(0, 8).map((j) => (
                      <li key={j.id} className="flex items-center justify-between py-1 border-b border-[var(--border-subtle)] last:border-none">
                        <span>
                          Job #{j.id} ({j.jobType}) — <strong className="capitalize">{j.state}</strong> · {j.processedCount} processed, {j.skippedCount} skipped, {j.errorCount} errors
                        </span>
                        <span className="text-[11px] text-[var(--text-tertiary)]">{formatDate(j.startedAt)}</span>
                      </li>
                    ))}
                  </ul>
                )}
              </section>

              <section className="p-5 rounded-xl bg-[var(--bg-surface)] border border-[var(--border-subtle)] space-y-3">
                <h2 className="text-[15px] font-semibold">Event Log</h2>
                {events.length === 0 ? (
                  <p className="text-[13px] text-[var(--text-secondary)]">No events logged yet.</p>
                ) : (
                  <ul className="space-y-1.5 text-[12.5px]">
                    {events.slice(0, 20).map((ev) => (
                      <li key={ev.id} className="flex items-center justify-between py-1 border-b border-[var(--border-subtle)] last:border-none">
                        <div className="flex items-center gap-2 min-w-0">
                          <span className="px-1.5 py-0.5 rounded bg-[var(--bg-elevated)] text-[11px] uppercase">{ev.severity}</span>
                          <span className="truncate">{ev.message}</span>
                        </div>
                        <span className="text-[11px] text-[var(--text-tertiary)] shrink-0 ml-3">{formatDate(ev.createdAt)}</span>
                      </li>
                    ))}
                  </ul>
                )}
              </section>
            </>
          )}

          {route === 'recent' && (
            <>
              <header className="flex items-center justify-between">
                <div>
                  <h1 className="text-[22px] font-semibold">Recent Searches</h1>
                  <p className="text-[13.5px] text-[var(--text-secondary)] mt-1">
                    Stored locally in SQLite. Separate from the 5-minute in-memory floating query.
                  </p>
                </div>
                {recentSearches.length > 0 && (
                  <button
                    type="button"
                    onClick={() => void bridge.request('history.clear').then(refreshData)}
                    className="px-3 py-1.5 rounded-lg border border-[var(--border-subtle)] text-[13px] hover:bg-[var(--state-hover)]"
                  >
                    Clear All
                  </button>
                )}
              </header>
              <div className="p-5 rounded-xl bg-[var(--bg-surface)] border border-[var(--border-subtle)]">
                {recentSearches.length === 0 ? (
                  <div className="text-[13.5px] text-[var(--text-secondary)]">No recent searches recorded yet.</div>
                ) : (
                  <ul className="space-y-2 text-[13.5px]">
                    {recentSearches.map((r) => (
                      <li key={r.id} className="flex items-center justify-between py-1.5 border-b border-[var(--border-subtle)] last:border-none gap-3">
                        <button
                          type="button"
                          onClick={() => void bridge.request('window.openMain', { action: 'showFloating' })}
                          className="font-medium hover:text-[var(--accent-primary)] text-left truncate flex-1"
                        >
                          {r.query}
                        </button>
                        <span className="text-[12px] text-[var(--text-tertiary)] shrink-0">{formatDate(r.lastUsedUtc)}</span>
                        <IconActionButton
                          title="Remove entry"
                          onClick={() => void bridge.request('history.remove', { historyId: r.id }).then(refreshData)}
                          icon={<Trash2 className="w-3.5 h-3.5" />}
                        />
                      </li>
                    ))}
                  </ul>
                )}
              </div>
            </>
          )}

          {route === 'favorites' && (
            <>
              <header className="flex items-center justify-between gap-4">
                <div>
                  <h1 className="text-[22px] font-semibold">Favorites</h1>
                  <p className="text-[13.5px] text-[var(--text-secondary)] mt-1">
                    Starred files and folders for quick access.
                  </p>
                </div>
                <input
                  type="text"
                  value={favFilter}
                  onChange={(e) => setFavFilter(e.target.value)}
                  placeholder="Filter favorites..."
                  className="px-3 py-1.5 rounded-lg bg-[var(--bg-surface)] border border-[var(--border-subtle)] text-[13px] outline-none"
                />
              </header>
              <div className="p-5 rounded-xl bg-[var(--bg-surface)] border border-[var(--border-subtle)]">
                {filteredFavorites.length === 0 ? (
                  <div className="text-[13.5px] text-[var(--text-secondary)]">
                    No favorites match. Star any result in Quick Search.
                  </div>
                ) : (
                  <ul className="space-y-2 text-[13.5px]">
                    {filteredFavorites.map((fav) => (
                      <li key={fav.id} className="flex items-center justify-between py-2 border-b border-[var(--border-subtle)] last:border-none gap-4">
                        <div className="min-w-0 flex-1">
                          <div className="font-medium truncate">{fav.fileName}</div>
                          <div className="text-[12px] text-[var(--text-secondary)] truncate">{fav.displayPath}</div>
                        </div>
                        <div className="flex gap-1.5 shrink-0">
                          <IconActionButton title="Open" onClick={() => void bridge.request('file.open', { fileId: fav.id }).catch((e) => setStatusBanner(e.message))} icon={<ExternalLink className="w-4 h-4" />} />
                          <IconActionButton title="Open Folder" onClick={() => void bridge.request('file.openFolder', { fileId: fav.id }).catch((e) => setStatusBanner(e.message))} icon={<FolderOpen className="w-4 h-4" />} />
                          <IconActionButton title="Copy Path" onClick={() => void bridge.request('file.copyPath', { fileId: fav.id }).then(() => setStatusBanner('Path copied to clipboard.'))} icon={<Copy className="w-4 h-4" />} />
                          <IconActionButton title="Remove Favorite" onClick={() => void bridge.request('favorite.toggle', { fileId: fav.id, isFavorite: false }).then(refreshData)} icon={<Trash2 className="w-4 h-4 text-[var(--status-error)]" />} />
                        </div>
                      </li>
                    ))}
                  </ul>
                )}
              </div>
            </>
          )}

          {route === 'settings' && (
            <>
              <header>
                <h1 className="text-[22px] font-semibold">Settings</h1>
                <p className="text-[13.5px] text-[var(--text-secondary)] mt-1">
                  All settings persist locally and apply immediately.
                </p>
              </header>

              {/* 1. General */}
              <section className="p-5 rounded-xl bg-[var(--bg-surface)] border border-[var(--border-subtle)] space-y-4">
                <h2 className="text-[15px] font-semibold">General</h2>
                <SettingsToggle label="Start with Windows" description="Launch FindIt in the background on sign-in." checked={settings.startWithWindows} onCheckedChange={(v) => void updateSettings({ startWithWindows: v })} />
                <SettingsToggle label="Stay in System Tray" description="Keep Quick Search active when closing the main window." checked={settings.stayInTray} onCheckedChange={(v) => void updateSettings({ stayInTray: v })} />
                <SettingsToggle label="Show Notifications" description="Display tray notifications for status updates." checked={settings.showNotifications} onCheckedChange={(v) => void updateSettings({ showNotifications: v })} />
                <div className="flex items-center justify-between">
                  <div>
                    <div className="text-[14px] font-medium">Floating Query Persistence</div>
                    <div className="text-[12.5px] text-[var(--text-secondary)]">Keep last floating query in memory (0 = disabled).</div>
                  </div>
                  <select
                    value={settings.floatingQueryTtlMinutes}
                    onChange={(e) => void updateSettings({ floatingQueryTtlMinutes: Number(e.target.value) })}
                    className="px-3 py-1.5 rounded-lg bg-[var(--bg-elevated)] border border-[var(--border-subtle)] text-[13px]"
                  >
                    <option value={0}>Disabled (clear on close)</option>
                    <option value={5}>5 minutes (default)</option>
                    <option value={15}>15 minutes</option>
                  </select>
                </div>
              </section>

              {/* 2. Appearance */}
              <section className="p-5 rounded-xl bg-[var(--bg-surface)] border border-[var(--border-subtle)] space-y-4">
                <h2 className="text-[15px] font-semibold">Appearance</h2>
                <div className="flex items-center justify-between">
                  <div>
                    <div className="text-[14px] font-medium">Theme</div>
                    <div className="text-[12.5px] text-[var(--text-secondary)]">Synchronized across floating bar and main window.</div>
                  </div>
                  <div role="radiogroup" className="flex gap-2">
                    {(['system', 'dark', 'light'] as ThemePreference[]).map((mode) => (
                      <button
                        key={mode}
                        type="button"
                        role="radio"
                        aria-checked={settings.theme === mode}
                        onClick={() => void updateSettings({ theme: mode })}
                        className={`px-3 py-1.5 rounded-lg text-[13px] flex items-center gap-1.5 border ${
                          settings.theme === mode
                            ? 'bg-[var(--accent-subtle)] border-[var(--accent-primary)] text-[var(--accent-primary)] font-medium'
                            : 'border-[var(--border-subtle)] text-[var(--text-secondary)] hover:bg-[var(--state-hover)]'
                        }`}
                      >
                        {mode === 'system' ? <Monitor className="w-3.5 h-3.5" /> : mode === 'dark' ? <Moon className="w-3.5 h-3.5" /> : <Sun className="w-3.5 h-3.5" />}
                        <span className="capitalize">{mode}</span>
                      </button>
                    ))}
                  </div>
                </div>
                <SettingsToggle label="Reduced Motion" description="Disable window and panel transitions." checked={settings.reducedMotion} onCheckedChange={(v) => void updateSettings({ reducedMotion: v })} />
                <div className="flex items-center justify-between">
                  <div>
                    <div className="text-[14px] font-medium">Default Preview Mode</div>
                    <div className="text-[12.5px] text-[var(--text-secondary)]">Initial preview layout in Quick Search.</div>
                  </div>
                  <select
                    value={settings.defaultPreviewMode}
                    onChange={(e) => void updateSettings({ defaultPreviewMode: e.target.value as AppSettings['defaultPreviewMode'] })}
                    className="px-3 py-1.5 rounded-lg bg-[var(--bg-elevated)] border border-[var(--border-subtle)] text-[13px]"
                  >
                    <option value="compact">Compact (default)</option>
                    <option value="expanded">Expanded</option>
                    <option value="none">Hidden (Ctrl+P to open)</option>
                  </select>
                </div>
              </section>

              {/* 3. Search */}
              <section className="p-5 rounded-xl bg-[var(--bg-surface)] border border-[var(--border-subtle)] space-y-4">
                <h2 className="text-[15px] font-semibold flex items-center gap-2"><Sliders className="w-4 h-4 text-[var(--accent-primary)]" /> Search</h2>
                <div className="flex items-center justify-between">
                  <div>
                    <div className="text-[14px] font-medium">Result Limit</div>
                    <div className="text-[12.5px] text-[var(--text-secondary)]">Maximum results shown per query.</div>
                  </div>
                  <select value={settings.resultLimit} onChange={(e) => void updateSettings({ resultLimit: Number(e.target.value) })} className="px-3 py-1.5 rounded-lg bg-[var(--bg-elevated)] border border-[var(--border-subtle)] text-[13px]">
                    <option value={25}>25</option>
                    <option value={50}>50 (default)</option>
                    <option value={100}>100</option>
                  </select>
                </div>
                <SettingsToggle label="Save Recent Searches" description="Record queries when opening a search result." checked={settings.saveSearchHistory} onCheckedChange={(v) => void updateSettings({ saveSearchHistory: v })} />
              </section>

              {/* 4. Indexing */}
              <section className="p-5 rounded-xl bg-[var(--bg-surface)] border border-[var(--border-subtle)] space-y-4">
                <h2 className="text-[15px] font-semibold">Indexing & Exclusions</h2>
                <div className="flex items-center justify-between">
                  <div>
                    <div className="text-[14px] font-medium">Extraction Workers</div>
                    <div className="text-[12.5px] text-[var(--text-secondary)]">Bounded background concurrency (1–4).</div>
                  </div>
                  <select value={settings.extractionConcurrency} onChange={(e) => void updateSettings({ extractionConcurrency: Number(e.target.value) })} className="px-3 py-1.5 rounded-lg bg-[var(--bg-elevated)] border border-[var(--border-subtle)] text-[13px]">
                    <option value={1}>1 (Low CPU)</option>
                    <option value={2}>2 (Balanced)</option>
                    <option value={4}>4 (Fast)</option>
                  </select>
                </div>
                <div className="space-y-1.5">
                  <div className="text-[13px] font-medium">Excluded Folders (comma-separated)</div>
                  <input
                    type="text"
                    value={settings.excludedFolders}
                    onChange={(e) => void updateSettings({ excludedFolders: e.target.value })}
                    className="w-full px-3 py-1.5 rounded-lg bg-[var(--bg-elevated)] border border-[var(--border-subtle)] text-[13px]"
                  />
                </div>
              </section>

              {/* 5. Shortcuts */}
              <section className="p-5 rounded-xl bg-[var(--bg-surface)] border border-[var(--border-subtle)] space-y-4">
                <div className="flex items-center justify-between">
                  <div>
                    <h2 className="text-[15px] font-semibold flex items-center gap-2"><Keyboard className="w-4 h-4 text-[var(--accent-primary)]" /> Global Shortcut</h2>
                    <p className="text-[12.5px] text-[var(--text-secondary)] mt-0.5">Default is Alt + Space. Conflicts are reported clearly.</p>
                  </div>
                  <span className="px-2.5 py-1 rounded-md bg-[var(--bg-elevated)] text-[12.5px] font-mono">{hotkeyStatus.displayText}</span>
                </div>
                <div className="flex flex-wrap gap-2">
                  {HOTKEY_PRESETS.map((preset) => (
                    <button
                      key={preset.displayText}
                      type="button"
                      onClick={() => void applyHotkeyPreset(preset)}
                      className={`px-3 py-1.5 rounded-lg text-[12.5px] border ${
                        settings.hotkey.displayText === preset.displayText
                          ? 'bg-[var(--accent-subtle)] border-[var(--accent-primary)] text-[var(--accent-primary)]'
                          : 'border-[var(--border-subtle)] text-[var(--text-secondary)] hover:bg-[var(--state-hover)]'
                      }`}
                    >
                      {preset.displayText}
                    </button>
                  ))}
                </div>
                {hotkeyFeedback && <div className="text-[12.5px] text-[var(--text-secondary)]">{hotkeyFeedback}</div>}
              </section>

              {/* 6. Storage, Privacy & Advanced */}
              <section className="p-5 rounded-xl bg-[var(--bg-surface)] border border-[var(--border-subtle)] space-y-4">
                <h2 className="text-[15px] font-semibold flex items-center gap-2"><Shield className="w-4 h-4 text-[var(--status-success)]" /> Storage, Privacy & Diagnostics</h2>
                {storageInfo && (
                  <div className="text-[12.5px] text-[var(--text-secondary)] space-y-1">
                    <div><strong className="text-[var(--text-primary)]">Database:</strong> {storageInfo.databasePath} ({formatBytes(storageInfo.databaseBytes)})</div>
                    <div><strong className="text-[var(--text-primary)]">Mode:</strong> {storageInfo.isPortable ? 'Portable' : 'Standard Installed'}</div>
                  </div>
                )}
                <div className="flex flex-wrap gap-2">
                  <button
                    type="button"
                    onClick={() =>
                      void bridge.request<{ ok: boolean; message: string }>('storage.verify').then((r) => setStatusBanner(r.message))
                    }
                    className="px-3 py-1.5 rounded-lg border border-[var(--border-subtle)] text-[13px] hover:bg-[var(--state-hover)] flex items-center gap-1.5"
                  >
                    <Database className="w-3.5 h-3.5" /> Verify Database
                  </button>
                  <button
                    type="button"
                    onClick={() =>
                      void bridge.request<{ exported: boolean; path?: string }>('diagnostics.export', { includePaths: settings.includePathsInDiagnostics }).then((r) => {
                        if (r.exported) setStatusBanner(`Diagnostic report saved (paths redacted by default).`);
                      })
                    }
                    className="px-3 py-1.5 rounded-lg border border-[var(--border-subtle)] text-[13px] hover:bg-[var(--state-hover)] flex items-center gap-1.5"
                  >
                    <Download className="w-3.5 h-3.5" /> Export Diagnostics
                  </button>
                  <button
                    type="button"
                    onClick={() =>
                      setConfirmModal({
                        title: 'Reset Search Index?',
                        description: 'Clears all indexed file metadata and FTS5 content. Your original files on disk are untouched.',
                        confirmLabel: 'Reset Index',
                        onConfirm: async () => {
                          await bridge.request('storage.resetIndex');
                          await refreshData();
                          setStatusBanner('Search index cleared.');
                        }
                      })
                    }
                    className="px-3 py-1.5 rounded-lg border border-[var(--border-subtle)] text-[13px] text-[var(--status-error)] hover:bg-[var(--state-hover)]"
                  >
                    Reset Index
                  </button>
                  <button
                    type="button"
                    onClick={() =>
                      setConfirmModal({
                        title: 'Reset All FindIt Data?',
                        description: 'Clears locations, index, favorites, and search history. Original files on disk are untouched.',
                        confirmLabel: 'Reset All Data',
                        onConfirm: async () => {
                          await bridge.request('storage.resetAll');
                          await refreshData();
                          setStatusBanner('All local FindIt data cleared.');
                        }
                      })
                    }
                    className="px-3 py-1.5 rounded-lg border border-[var(--border-subtle)] text-[13px] text-[var(--status-error)] hover:bg-[var(--state-hover)]"
                  >
                    Reset All Data
                  </button>
                </div>
              </section>
            </>
          )}

          {route === 'about' && (
            <>
              <header>
                <h1 className="text-[22px] font-semibold">About FindIt</h1>
              </header>
              <div className="p-5 rounded-xl bg-[var(--bg-surface)] border border-[var(--border-subtle)] space-y-2.5 text-[13.5px] text-[var(--text-secondary)]">
                <div className="text-[var(--text-primary)] font-semibold text-[16px]">FindIt v{appVersion}</div>
                <div>Tagline: Find anything. Anywhere on your PC.</div>
                <div>License: MIT License</div>
                <div>Stack: .NET 10 LTS · WPF · Evergreen WebView2 · React 19 · SQLite FTS5 · PdfPig · Open XML SDK</div>
                <div className="pt-2 space-y-1 text-[12.5px] text-[var(--text-tertiary)]">
                  <div>Repository: https://github.com/MHazeemShafi/findit</div>
                  <div>Documentation: https://github.com/MHazeemShafi/findit/tree/main/docs/findit-planning</div>
                  <div>Issues: https://github.com/MHazeemShafi/findit/issues</div>
                </div>
              </div>
            </>
          )}
        </div>
      </main>

      {/* Confirmation Dialog */}
      <Dialog.Root open={!!confirmModal} onOpenChange={(o) => !o && setConfirmModal(null)}>
        <Dialog.Portal>
          <Dialog.Overlay className="fixed inset-0 bg-black/50 z-50" />
          <Dialog.Content className="fixed top-1/2 left-1/2 -translate-x-1/2 -translate-y-1/2 w-[420px] p-6 rounded-2xl bg-[var(--bg-surface)] border border-[var(--border-subtle)] shadow-2xl z-50 space-y-4">
            <Dialog.Title className="text-[17px] font-semibold text-[var(--text-primary)]">
              {confirmModal?.title}
            </Dialog.Title>
            <Dialog.Description className="text-[13.5px] text-[var(--text-secondary)] leading-relaxed">
              {confirmModal?.description}
            </Dialog.Description>
            <div className="flex justify-end gap-2 pt-2">
              <button
                type="button"
                onClick={() => setConfirmModal(null)}
                className="px-3.5 py-1.5 rounded-lg border border-[var(--border-subtle)] text-[13px] hover:bg-[var(--state-hover)]"
              >
                Cancel
              </button>
              <button
                type="button"
                onClick={() => {
                  const fn = confirmModal?.onConfirm;
                  setConfirmModal(null);
                  if (fn) void fn();
                }}
                className="px-3.5 py-1.5 rounded-lg bg-[var(--status-error)] text-white text-[13px] font-medium hover:opacity-90"
              >
                {confirmModal?.confirmLabel}
              </button>
            </div>
          </Dialog.Content>
        </Dialog.Portal>
      </Dialog.Root>
    </div>
  );
}

function RealIndexedFilesView({ locations }: { locations: IndexedLocation[] }) {
  const [items, setItems] = useState<IndexedFileRow[]>([]);
  const [totalCount, setTotalCount] = useState(0);
  const [category, setCategory] = useState('all');
  const [locationId, setLocationId] = useState<string>('all');
  const [sortBy, setSortBy] = useState('modified');
  const [sortDir, setSortDir] = useState<'asc' | 'desc'>('desc');
  const parentRef = useRef<HTMLDivElement>(null);

  const loadFiles = useCallback(async () => {
    try {
      const res = await bridge.request<{ items: IndexedFileRow[]; totalCount: number }>('files.query', {
        locationId: locationId === 'all' ? null : Number(locationId),
        category,
        sortBy,
        sortDir,
        offset: 0,
        limit: 500
      });
      setItems(res.items);
      setTotalCount(res.totalCount);
    } catch {
      setItems([]);
      setTotalCount(0);
    }
  }, [category, locationId, sortBy, sortDir]);

  useEffect(() => {
    void loadFiles();
  }, [loadFiles]);

  const virtualizer = useVirtualizer({
    count: items.length,
    getScrollElement: () => parentRef.current,
    estimateSize: () => 44,
    overscan: 10
  });

  const toggleSort = (col: string) => {
    if (sortBy === col) setSortDir((d) => (d === 'asc' ? 'desc' : 'asc'));
    else {
      setSortBy(col);
      setSortDir('asc');
    }
  };

  return (
    <>
      <header className="flex items-center justify-between gap-4">
        <div>
          <h1 className="text-[22px] font-semibold">Indexed Files</h1>
          <p className="text-[13.5px] text-[var(--text-secondary)] mt-1">
            {totalCount.toLocaleString()} indexed entries in SQLite (virtualized view, up to 500 sorted rows).
          </p>
        </div>
        <div className="flex gap-2">
          <select aria-label="Filter by location" value={locationId} onChange={(e) => setLocationId(e.target.value)} className="px-3 py-1.5 rounded-lg bg-[var(--bg-surface)] border border-[var(--border-subtle)] text-[13px]">
            <option value="all">All Locations</option>
            {locations.map((l) => (
              <option key={l.id} value={String(l.id)}>{l.displayName}</option>
            ))}
          </select>
          <select aria-label="Filter by file type" value={category} onChange={(e) => setCategory(e.target.value)} className="px-3 py-1.5 rounded-lg bg-[var(--bg-surface)] border border-[var(--border-subtle)] text-[13px]">
            <option value="all">All Types</option>
            <option value="document">Documents</option>
            <option value="code">Code</option>
            <option value="text">Text</option>
            <option value="image">Images</option>
            <option value="folder">Folders</option>
            <option value="other">Other</option>
          </select>
        </div>
      </header>

      <div className="rounded-xl bg-[var(--bg-surface)] border border-[var(--border-subtle)] overflow-hidden">
        <div className="px-4 py-2.5 border-b border-[var(--border-subtle)] flex items-center text-[12px] font-semibold text-[var(--text-secondary)]">
          <button type="button" onClick={() => toggleSort('name')} className="w-[26%] text-left hover:text-[var(--text-primary)]">Name</button>
          <button type="button" onClick={() => toggleSort('type')} className="w-[8%] text-left hover:text-[var(--text-primary)]">Type</button>
          <button type="button" onClick={() => toggleSort('location')} className="w-[22%] text-left hover:text-[var(--text-primary)]">Location</button>
          <button type="button" onClick={() => toggleSort('size')} className="w-[9%] text-right hover:text-[var(--text-primary)]">Size</button>
          <button type="button" onClick={() => toggleSort('modified')} className="w-[14%] text-right hover:text-[var(--text-primary)]">Modified</button>
          <button type="button" onClick={() => toggleSort('status')} className="w-[11%] text-right hover:text-[var(--text-primary)]">Status</button>
          <span className="w-[10%] text-right">Actions</span>
        </div>

        <div ref={parentRef} className="h-[430px] overflow-auto">
          {items.length === 0 ? (
            <div className="py-16 text-center text-[13.5px] text-[var(--text-secondary)]">No indexed files match the current filter.</div>
          ) : (
            <div style={{ height: `${virtualizer.getTotalSize()}px`, position: 'relative' }}>
              {virtualizer.getVirtualItems().map((vRow) => {
                const row = items[vRow.index];
                return (
                  <div
                    key={row.id}
                    style={{ position: 'absolute', top: 0, left: 0, width: '100%', height: `${vRow.size}px`, transform: `translateY(${vRow.start}px)` }}
                    className="px-4 flex items-center border-b border-[var(--border-subtle)] text-[12.5px] hover:bg-[var(--state-hover)]"
                  >
                    <span className="font-medium truncate w-[26%] pr-2" title={row.displayPath}>{row.fileName}</span>
                    <span className="text-[var(--text-secondary)] w-[8%] truncate">{row.isDirectory ? 'folder' : row.extension || row.category}</span>
                    <span className="text-[var(--text-secondary)] truncate w-[22%] pr-2" title={row.parentPath}>{row.parentPath}</span>
                    <span className="text-[var(--text-secondary)] w-[9%] text-right">{row.isDirectory ? '—' : formatBytes(row.sizeBytes)}</span>
                    <span className="text-[var(--text-tertiary)] w-[14%] text-right truncate pl-2">{formatDate(row.modifiedUtc)}</span>
                    <span className="text-[var(--text-tertiary)] w-[11%] text-right truncate pl-2">{row.contentStatus}</span>
                    <div className="w-[10%] flex justify-end gap-1">
                      <button type="button" title="Open" onClick={() => void bridge.request('file.open', { fileId: row.id })} className="p-1 rounded hover:bg-[var(--bg-elevated)]"><ExternalLink className="w-3.5 h-3.5" /></button>
                      <button type="button" title="Open folder" onClick={() => void bridge.request('file.openFolder', { fileId: row.id })} className="p-1 rounded hover:bg-[var(--bg-elevated)]"><FolderOpen className="w-3.5 h-3.5" /></button>
                      <button type="button" title="Copy path" onClick={() => void bridge.request('file.copyPath', { fileId: row.id })} className="p-1 rounded hover:bg-[var(--bg-elevated)]"><Copy className="w-3.5 h-3.5" /></button>
                    </div>
                  </div>
                );
              })}
            </div>
          )}
        </div>
      </div>
    </>
  );
}

function IconActionButton({ title, onClick, icon }: { title: string; onClick: () => void; icon: React.ReactNode }) {
  return (
    <button type="button" title={title} aria-label={title} onClick={onClick} className="p-2 rounded-lg border border-[var(--border-subtle)] text-[var(--text-secondary)] hover:text-[var(--text-primary)] hover:bg-[var(--state-hover)] transition-colors">
      {icon}
    </button>
  );
}

function StatCard({ title, value, subtitle }: { title: string; value: string; subtitle: string }) {
  return (
    <div className="p-4 rounded-xl bg-[var(--bg-surface)] border border-[var(--border-subtle)]">
      <div className="text-[12px] text-[var(--text-secondary)]">{title}</div>
      <div className="text-[18px] font-semibold mt-1 capitalize truncate">{value}</div>
      <div className="text-[11.5px] text-[var(--text-tertiary)] mt-0.5 truncate">{subtitle}</div>
    </div>
  );
}

function SettingsToggle({ label, description, checked, onCheckedChange }: { label: string; description: string; checked: boolean; onCheckedChange: (checked: boolean) => void }) {
  return (
    <div className="flex items-center justify-between gap-4">
      <div>
        <div className="text-[14px] font-medium">{label}</div>
        <div className="text-[12.5px] text-[var(--text-secondary)]">{description}</div>
      </div>
      <Switch.Root checked={checked} onCheckedChange={onCheckedChange} className="w-10 h-6 rounded-full bg-[var(--bg-elevated)] data-[state=checked]:bg-[var(--accent-primary)] relative transition-colors outline-none focus-visible:ring-2 focus-visible:ring-[var(--accent-primary)]">
        <Switch.Thumb className="block w-4 h-4 rounded-full bg-white transition-transform translate-x-1 data-[state=checked]:translate-x-5" />
      </Switch.Root>
    </div>
  );
}
