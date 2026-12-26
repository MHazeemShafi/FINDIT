import { useEffect, useState } from 'react';
import {
  Check,
  CheckCircle2,
  FolderPlus,
  HardDrive,
  Keyboard,
  Monitor,
  Moon,
  Search,
  ShieldCheck,
  Sun
} from 'lucide-react';
import {
  bridge,
  type AppSettings,
  type HotkeyConfig,
  type HotkeyStatus,
  type ThemePreference
} from '../bridge/client';

interface CommonFolder {
  label: string;
  path: string;
}

interface FixedDrive {
  label: string;
  path: string;
  totalGb: number;
  freeGb: number;
}

const HOTKEY_PRESETS: HotkeyConfig[] = [
  { modifiers: 0x0001, virtualKey: 0x20, displayText: 'Alt + Space' },
  { modifiers: 0x0002, virtualKey: 0x20, displayText: 'Ctrl + Space' },
  { modifiers: 0x0003, virtualKey: 0x46, displayText: 'Ctrl + Alt + F' },
  { modifiers: 0x0005, virtualKey: 0x20, displayText: 'Alt + Shift + Space' }
];

export function OnboardingWizard({
  settings,
  hotkeyStatus,
  onSettingsPatch,
  onComplete
}: {
  settings: AppSettings;
  hotkeyStatus: HotkeyStatus;
  onSettingsPatch: (patch: Partial<AppSettings>) => Promise<void>;
  onComplete: () => void;
}) {
  const [step, setStep] = useState(1);
  const [commonFolders, setCommonFolders] = useState<CommonFolder[]>([]);
  const [drives, setDrives] = useState<FixedDrive[]>([]);
  const [selectedPaths, setSelectedPaths] = useState<{ path: string; isFullDrive: boolean }[]>([]);
  const [hotkeyMessage, setHotkeyMessage] = useState<string | null>(null);
  const [indexingStarted, setIndexingStarted] = useState(false);

  useEffect(() => {
    void bridge
      .request<{ folders: CommonFolder[]; drives: FixedDrive[] }>('onboarding.commonFolders')
      .then((res) => {
        setCommonFolders(res.folders);
        setDrives(res.drives);
      })
      .catch(() => {});
  }, []);

  const togglePath = (path: string, isFullDrive: boolean) => {
    setSelectedPaths((prev) =>
      prev.some((p) => p.path.toLowerCase() === path.toLowerCase())
        ? prev.filter((p) => p.path.toLowerCase() !== path.toLowerCase())
        : [...prev, { path, isFullDrive }]
    );
  };

  const addCustomFolder = async () => {
    const res = await bridge.request<{ path: string | null }>('locations.pickFolder');
    if (res.path && !selectedPaths.some((p) => p.path.toLowerCase() === res.path!.toLowerCase())) {
      setSelectedPaths((prev) => [...prev, { path: res.path!, isFullDrive: false }]);
    }
  };

  const selectHotkey = async (preset: HotkeyConfig) => {
    setHotkeyMessage(null);
    const status = await bridge.request<HotkeyStatus>('hotkey.test', preset);
    if (!status.isRegistered) {
      setHotkeyMessage(status.errorMessage ?? 'Shortcut conflict detected.');
      return;
    }
    await onSettingsPatch({ hotkey: preset });
    setHotkeyMessage(`Registered ${preset.displayText} successfully.`);
  };

  const beginIndexingAndFinish = async () => {
    setIndexingStarted(true);
    for (const loc of selectedPaths) {
      try {
        await bridge.request('locations.add', { path: loc.path, isFullDrive: loc.isFullDrive });
      } catch {
        // Skip inaccessible folder without blocking setup
      }
    }
    await bridge.request('onboarding.complete');
    onComplete();
  };

  return (
    <div className="w-full h-full flex items-center justify-center bg-[var(--bg-main)] text-[var(--text-primary)] p-6">
      <div className="w-full max-w-[660px] rounded-2xl bg-[var(--bg-surface)] border border-[var(--border-subtle)] shadow-2xl overflow-hidden flex flex-col">
        {/* Progress Header */}
        <div className="px-7 pt-6 pb-4 border-b border-[var(--border-subtle)] flex items-center justify-between">
          <div className="flex items-center gap-2.5">
            <div className="w-7 h-7 rounded-lg bg-[var(--accent-primary)] flex items-center justify-center text-white">
              <Search className="w-4 h-4" />
            </div>
            <span className="font-semibold text-[15px]">FindIt Setup</span>
          </div>
          <span className="text-[12px] text-[var(--text-secondary)]">Step {step} of 7</span>
        </div>

        {/* Step Content */}
        <div className="p-7 min-h-[340px] flex flex-col justify-between">
          {step === 1 && (
            <div className="space-y-4">
              <h1 className="text-[22px] font-semibold">Find anything. Anywhere on your PC.</h1>
              <p className="text-[14px] text-[var(--text-secondary)] leading-relaxed">
                FindIt is a fast, Spotlight-inspired universal search utility for Windows.
              </p>
              <div className="grid grid-cols-2 gap-3 pt-2 text-[13px]">
                <div className="p-3.5 rounded-xl bg-[var(--bg-elevated)] space-y-1">
                  <div className="font-medium">Filename & Full-Text Search</div>
                  <div className="text-[var(--text-secondary)] text-[12px]">
                    Search filenames, PDFs, Office docs, and source code locally.
                  </div>
                </div>
                <div className="p-3.5 rounded-xl bg-[var(--bg-elevated)] space-y-1">
                  <div className="font-medium flex items-center gap-1.5">
                    <ShieldCheck className="w-4 h-4 text-[var(--status-success)]" />
                    100% Local & Private
                  </div>
                  <div className="text-[var(--text-secondary)] text-[12px]">
                    No accounts, no cloud uploads, and original files stay read-only.
                  </div>
                </div>
              </div>
            </div>
          )}

          {step === 2 && (
            <div className="space-y-4">
              <div>
                <h2 className="text-[19px] font-semibold">Select Folders to Index</h2>
                <p className="text-[13px] text-[var(--text-secondary)] mt-1">
                  You control exactly which folders FindIt indexes. Nothing is preselected silently.
                </p>
              </div>
              <div className="grid grid-cols-2 gap-2.5">
                {commonFolders.map((f) => {
                  const active = selectedPaths.some((p) => p.path.toLowerCase() === f.path.toLowerCase());
                  return (
                    <button
                      key={f.path}
                      type="button"
                      onClick={() => togglePath(f.path, false)}
                      className={`p-3 rounded-xl border text-left flex items-center justify-between transition-colors ${
                        active
                          ? 'bg-[var(--accent-subtle)] border-[var(--accent-primary)]'
                          : 'border-[var(--border-subtle)] hover:bg-[var(--state-hover)]'
                      }`}
                    >
                      <div className="min-w-0 pr-2">
                        <div className="text-[13.5px] font-medium">{f.label}</div>
                        <div className="text-[11.5px] text-[var(--text-secondary)] truncate">{f.path}</div>
                      </div>
                      {active && <Check className="w-4 h-4 text-[var(--accent-primary)] shrink-0" />}
                    </button>
                  );
                })}
              </div>
              <button
                type="button"
                onClick={() => void addCustomFolder()}
                className="px-3.5 py-2 rounded-lg border border-[var(--border-subtle)] text-[13px] hover:bg-[var(--state-hover)] flex items-center gap-2"
              >
                <FolderPlus className="w-4 h-4" />
                Add Custom Folder...
              </button>
              {selectedPaths.length > 0 && (
                <div className="text-[12px] text-[var(--text-secondary)]">
                  Selected: {selectedPaths.length} location(s)
                </div>
              )}
            </div>
          )}

          {step === 3 && (
            <div className="space-y-4">
              <div>
                <h2 className="text-[19px] font-semibold">Optional Full-Drive Indexing</h2>
                <p className="text-[13px] text-[var(--text-secondary)] mt-1">
                  Indexing an entire drive is optional. It increases initial scan time, CPU usage, and local database size.
                </p>
              </div>
              <div className="space-y-2">
                {drives.map((d) => {
                  const active = selectedPaths.some((p) => p.path.toLowerCase() === d.path.toLowerCase());
                  return (
                    <button
                      key={d.path}
                      type="button"
                      onClick={() => togglePath(d.path, true)}
                      className={`w-full p-3.5 rounded-xl border text-left flex items-center justify-between transition-colors ${
                        active
                          ? 'bg-[var(--accent-subtle)] border-[var(--accent-primary)]'
                          : 'border-[var(--border-subtle)] hover:bg-[var(--state-hover)]'
                      }`}
                    >
                      <div className="flex items-center gap-3">
                        <HardDrive className="w-4 h-4 text-[var(--text-secondary)]" />
                        <div>
                          <div className="text-[13.5px] font-medium">{d.label}</div>
                          <div className="text-[11.5px] text-[var(--text-secondary)]">
                            {d.freeGb} GB free of {d.totalGb} GB
                          </div>
                        </div>
                      </div>
                      {active && <Check className="w-4 h-4 text-[var(--accent-primary)]" />}
                    </button>
                  );
                })}
              </div>
            </div>
          )}

          {step === 4 && (
            <div className="space-y-4">
              <div>
                <h2 className="text-[19px] font-semibold">How should FindIt run?</h2>
                <p className="text-[13px] text-[var(--text-secondary)] mt-1">
                  You can change this anytime in Settings → General.
                </p>
              </div>
              <div className="space-y-2.5">
                <button
                  type="button"
                  onClick={() => void onSettingsPatch({ startWithWindows: true, stayInTray: true })}
                  className={`w-full p-4 rounded-xl border text-left transition-colors ${
                    settings.startWithWindows
                      ? 'bg-[var(--accent-subtle)] border-[var(--accent-primary)]'
                      : 'border-[var(--border-subtle)] hover:bg-[var(--state-hover)]'
                  }`}
                >
                  <div className="text-[14px] font-semibold">Start with Windows and stay in the system tray</div>
                  <div className="text-[12.5px] text-[var(--text-secondary)] mt-0.5">
                    Always ready in the background. Open Quick Search anytime with {settings.hotkey.displayText}.
                  </div>
                </button>
                <button
                  type="button"
                  onClick={() => void onSettingsPatch({ startWithWindows: false, stayInTray: false })}
                  className={`w-full p-4 rounded-xl border text-left transition-colors ${
                    !settings.startWithWindows
                      ? 'bg-[var(--accent-subtle)] border-[var(--accent-primary)]'
                      : 'border-[var(--border-subtle)] hover:bg-[var(--state-hover)]'
                  }`}
                >
                  <div className="text-[14px] font-semibold">Only run when manually opened</div>
                  <div className="text-[12.5px] text-[var(--text-secondary)] mt-0.5">
                    Do not automatically start with Windows.
                  </div>
                </button>
              </div>
            </div>
          )}

          {step === 5 && (
            <div className="space-y-4">
              <div>
                <h2 className="text-[19px] font-semibold flex items-center gap-2">
                  <Keyboard className="w-5 h-5 text-[var(--accent-primary)]" />
                  Global Shortcut
                </h2>
                <p className="text-[13px] text-[var(--text-secondary)] mt-1">
                  Default is Alt + Space. Test or choose an alternative if another app claims it.
                </p>
              </div>
              <div className="flex flex-wrap gap-2">
                {HOTKEY_PRESETS.map((p) => (
                  <button
                    key={p.displayText}
                    type="button"
                    onClick={() => void selectHotkey(p)}
                    className={`px-3.5 py-2 rounded-lg text-[13px] border ${
                      settings.hotkey.displayText === p.displayText
                        ? 'bg-[var(--accent-subtle)] border-[var(--accent-primary)] text-[var(--accent-primary)] font-medium'
                        : 'border-[var(--border-subtle)] hover:bg-[var(--state-hover)]'
                    }`}
                  >
                    {p.displayText}
                  </button>
                ))}
              </div>
              <div className="text-[12.5px] text-[var(--text-secondary)]">
                {hotkeyMessage ??
                  (hotkeyStatus.isRegistered
                    ? `Current shortcut "${hotkeyStatus.displayText}" is active.`
                    : hotkeyStatus.errorMessage)}
              </div>
            </div>
          )}

          {step === 6 && (
            <div className="space-y-4">
              <div>
                <h2 className="text-[19px] font-semibold">Appearance</h2>
                <p className="text-[13px] text-[var(--text-secondary)] mt-1">
                  Choose your preferred theme. System follows your Windows Dark/Light mode.
                </p>
              </div>
              <div className="grid grid-cols-3 gap-3">
                {(['system', 'dark', 'light'] as ThemePreference[]).map((mode) => (
                  <button
                    key={mode}
                    type="button"
                    onClick={() => void onSettingsPatch({ theme: mode })}
                    className={`p-4 rounded-xl border flex flex-col items-center gap-2 transition-colors ${
                      settings.theme === mode
                        ? 'bg-[var(--accent-subtle)] border-[var(--accent-primary)] text-[var(--accent-primary)] font-medium'
                        : 'border-[var(--border-subtle)] hover:bg-[var(--state-hover)]'
                    }`}
                  >
                    {mode === 'system' ? (
                      <Monitor className="w-5 h-5" />
                    ) : mode === 'dark' ? (
                      <Moon className="w-5 h-5" />
                    ) : (
                      <Sun className="w-5 h-5" />
                    )}
                    <span className="capitalize text-[13.5px]">{mode}</span>
                  </button>
                ))}
              </div>
            </div>
          )}

          {step === 7 && (
            <div className="space-y-4">
              <div className="flex items-center gap-2.5 text-[var(--status-success)]">
                <CheckCircle2 className="w-6 h-6" />
                <h2 className="text-[19px] font-semibold text-[var(--text-primary)]">Ready to Start Indexing</h2>
              </div>
              <p className="text-[13.5px] text-[var(--text-secondary)] leading-relaxed">
                {selectedPaths.length > 0
                  ? `FindIt will begin indexing ${selectedPaths.length} selected location(s) in the background. Filename search becomes available immediately while document content extraction continues.`
                  : 'You have not selected any folders yet. You can add folders anytime from Indexed Locations.'}
              </p>
            </div>
          )}

          {/* Footer Navigation */}
          <div className="pt-6 flex items-center justify-between border-t border-[var(--border-subtle)] mt-6">
            <button
              type="button"
              onClick={() => (step > 1 ? setStep(step - 1) : void beginIndexingAndFinish())}
              className="px-3.5 py-2 rounded-lg text-[13px] text-[var(--text-secondary)] hover:bg-[var(--state-hover)]"
            >
              {step > 1 ? 'Back' : 'Skip Setup'}
            </button>
            <div className="flex gap-2">
              {step < 7 ? (
                <button
                  type="button"
                  onClick={() => setStep(step + 1)}
                  className="px-4 py-2 rounded-lg bg-[var(--accent-primary)] text-white text-[13px] font-medium hover:opacity-90"
                >
                  Continue
                </button>
              ) : (
                <button
                  type="button"
                  disabled={indexingStarted}
                  onClick={() => void beginIndexingAndFinish()}
                  className="px-4 py-2 rounded-lg bg-[var(--accent-primary)] text-white text-[13px] font-medium hover:opacity-90 disabled:opacity-60"
                >
                  {indexingStarted ? 'Starting...' : 'Finish & Start Searching'}
                </button>
              )}
            </div>
          </div>
        </div>
      </div>
    </div>
  );
}
