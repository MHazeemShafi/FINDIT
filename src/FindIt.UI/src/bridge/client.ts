export type ThemePreference = 'system' | 'dark' | 'light';

export interface HotkeyConfig {
  modifiers: number;
  virtualKey: number;
  displayText: string;
}

export interface HotkeyStatus {
  isRegistered: boolean;
  displayText: string;
  errorMessage?: string | null;
}

export interface AppSettings {
  startWithWindows: boolean;
  stayInTray: boolean;
  startMinimized: boolean;
  showNotifications: boolean;
  notifyOnIndexingComplete: boolean;
  floatingQueryTtlMinutes: number;
  theme: ThemePreference;
  reducedMotion: boolean;
  defaultPreviewMode: 'compact' | 'expanded' | 'none';
  resultLimit: number;
  searchDebounceMs: number;
  enableFuzzyMatching: boolean;
  enableContentSearch: boolean;
  saveSearchHistory: boolean;
  backgroundIndexingEnabled: boolean;
  extractionConcurrency: number;
  reconciliationIntervalHours: number;
  maxExtractFileSizeMb: number;
  excludedExtensions: string;
  excludedFolders: string;
  includePathsInDiagnostics: boolean;
  hotkey: HotkeyConfig;
  onboardingCompleted: boolean;
}

export interface HandshakeData {
  appVersion: string;
  phase: string;
  isPortable: boolean;
  systemDark: boolean;
  settings: AppSettings;
  hotkeyStatus: HotkeyStatus;
}

interface BridgeResponse<T = unknown> {
  v: 1;
  id: string;
  ok: boolean;
  data?: T;
  error?: { code: string; message: string };
}

interface BridgeEvent<T = unknown> {
  v: 1;
  event: string;
  payload?: T;
}

type EventListener = (payload: unknown) => void;

class BridgeClient {
  private pending = new Map<
    string,
    { resolve: (val: unknown) => void; reject: (err: Error) => void }
  >();
  private listeners = new Map<string, Set<EventListener>>();
  private initialized = false;

  private ensureInit() {
    if (this.initialized) return;
    this.initialized = true;

    window.chrome?.webview?.addEventListener('message', (ev) => {
      const msg = ev.data as BridgeResponse & BridgeEvent;
      if (!msg || msg.v !== 1) return;

      if (typeof msg.id === 'string') {
        const entry = this.pending.get(msg.id);
        if (!entry) return;
        this.pending.delete(msg.id);
        if (msg.ok) {
          entry.resolve(msg.data);
        } else {
          entry.reject(new Error(msg.error?.message ?? 'Bridge command failed.'));
        }
      } else if (typeof msg.event === 'string') {
        const set = this.listeners.get(msg.event);
        set?.forEach((fn) => fn(msg.payload));
      }
    });
  }

  public request<T = unknown>(type: string, payload: unknown = {}): Promise<T> {
    this.ensureInit();
    const id = crypto.randomUUID();

    if (!window.chrome?.webview) {
      return Promise.reject(new Error('WebView2 host unavailable.'));
    }

    return new Promise<T>((resolve, reject) => {
      this.pending.set(id, {
        resolve: resolve as (val: unknown) => void,
        reject
      });
      window.chrome!.webview!.postMessage({ v: 1, id, type, payload });
    });
  }

  public on(event: string, listener: EventListener): () => void {
    this.ensureInit();
    let set = this.listeners.get(event);
    if (!set) {
      set = new Set();
      this.listeners.set(event, set);
    }
    set.add(listener);
    return () => set!.delete(listener);
  }
}

declare global {
  interface Window {
    chrome?: {
      webview?: {
        postMessage: (message: unknown) => void;
        addEventListener: (type: 'message', listener: (ev: { data: unknown }) => void) => void;
      };
    };
  }
}

export const bridge = new BridgeClient();
