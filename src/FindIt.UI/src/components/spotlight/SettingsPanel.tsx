import { ExternalLink, Monitor, Moon, Sun, X } from 'lucide-react';
import { type ThemePreference } from '../../bridge/client';
import { useTheme } from './ThemeProvider';

export function SettingsPanel({
  hotkeyLabel,
  startWithWindows,
  onThemeChange,
  onToggleStartup,
  onOpenFullApp,
  onClose
}: {
  hotkeyLabel: string;
  startWithWindows: boolean;
  onThemeChange: (mode: ThemePreference) => void;
  onToggleStartup: (enabled: boolean) => void;
  onOpenFullApp: () => void;
  onClose: () => void;
}) {
  const { themeMode } = useTheme();

  return (
    <div className="px-4 py-3 border-t border-[var(--border-subtle)] bg-[var(--bg-glass-pane)] space-y-3 text-[12.5px]">
      <div className="flex items-center justify-between">
        <span className="font-medium text-[var(--text-primary)]">Quick Settings</span>
        <button
          type="button"
          onClick={onClose}
          aria-label="Close quick settings"
          className="p-1 rounded hover:bg-[var(--state-hover)] text-[var(--text-secondary)]"
        >
          <X className="w-3.5 h-3.5" />
        </button>
      </div>

      <div className="flex items-center justify-between">
        <span className="text-[var(--text-secondary)]">Appearance</span>
        <div className="flex gap-1">
          {(['system', 'dark', 'light'] as ThemePreference[]).map((mode) => (
            <button
              key={mode}
              type="button"
              onClick={() => onThemeChange(mode)}
              className={`px-2.5 py-1 rounded-md text-[11.5px] flex items-center gap-1 capitalize transition-colors ${
                themeMode === mode
                  ? 'bg-[var(--accent-subtle)] text-[var(--accent-primary)] font-medium'
                  : 'text-[var(--text-secondary)] hover:bg-[var(--state-hover)]'
              }`}
            >
              {mode === 'system' ? <Monitor className="w-3 h-3" /> : mode === 'dark' ? <Moon className="w-3 h-3" /> : <Sun className="w-3 h-3" />}
              {mode}
            </button>
          ))}
        </div>
      </div>

      <div className="flex items-center justify-between">
        <span className="text-[var(--text-secondary)]">Run at Windows startup ({hotkeyLabel})</span>
        <button
          type="button"
          onClick={() => onToggleStartup(!startWithWindows)}
          className={`px-2.5 py-1 rounded-md text-[11.5px] transition-colors ${
            startWithWindows
              ? 'bg-[var(--accent-subtle)] text-[var(--accent-primary)] font-medium'
              : 'bg-[var(--bg-elevated)] text-[var(--text-secondary)]'
          }`}
        >
          {startWithWindows ? 'Enabled' : 'Manual only'}
        </button>
      </div>

      <div className="pt-1 flex justify-end">
        <button
          type="button"
          onClick={onOpenFullApp}
          className="text-[12px] text-[var(--accent-primary)] hover:underline flex items-center gap-1"
        >
          <ExternalLink className="w-3 h-3" />
          Open Indexed Folders & Full Settings
        </button>
      </div>
    </div>
  );
}
