import { createContext, useContext, useEffect, useState, type ReactNode } from 'react';
import { type ThemePreference } from '../../bridge/client';

interface ThemeContextValue {
  themeMode: ThemePreference;
  effectiveTheme: 'dark' | 'light';
  setThemeMode: (mode: ThemePreference) => void;
  setSystemDark: (dark: boolean) => void;
}

const ThemeContext = createContext<ThemeContextValue>({
  themeMode: 'system',
  effectiveTheme: 'dark',
  setThemeMode: () => {},
  setSystemDark: () => {}
});

export function ThemeProvider({ children }: { children: ReactNode }) {
  const [themeMode, setThemeMode] = useState<ThemePreference>('system');
  const [systemDark, setSystemDark] = useState(
    () => window.matchMedia('(prefers-color-scheme: dark)').matches
  );

  const effectiveTheme: 'dark' | 'light' =
    themeMode === 'system' ? (systemDark ? 'dark' : 'light') : themeMode;

  useEffect(() => {
    document.documentElement.setAttribute('data-theme', effectiveTheme);
  }, [effectiveTheme]);

  useEffect(() => {
    const mq = window.matchMedia('(prefers-color-scheme: dark)');
    const onChange = (e: MediaQueryListEvent) => setSystemDark(e.matches);
    mq.addEventListener('change', onChange);
    return () => mq.removeEventListener('change', onChange);
  }, []);

  return (
    <ThemeContext.Provider value={{ themeMode, effectiveTheme, setThemeMode, setSystemDark }}>
      {children}
    </ThemeContext.Provider>
  );
}

export function useTheme() {
  return useContext(ThemeContext);
}
