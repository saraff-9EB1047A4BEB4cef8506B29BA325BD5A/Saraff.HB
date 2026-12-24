import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import type { Language } from './index';
import {
  applyLanguage,
  getStoredPreference,
  resolveLanguage,
  savePreference,
  type LanguagePreference,
} from './language';

interface LanguageContextValue {
  preference: LanguagePreference;
  language: Language;
  setPreference: (preference: LanguagePreference) => void;
}

const LanguageContext = createContext<LanguageContextValue | null>(null);

export function LanguageProvider({ children }: { children: ReactNode }) {
  const queryClient = useQueryClient();
  const [preference, setPreferenceState] = useState<LanguagePreference>(() => getStoredPreference());
  const [language, setLanguage] = useState<Language>(() => resolveLanguage(getStoredPreference()));

  useEffect(() => {
    void applyLanguage(language);
  }, [language]);

  useEffect(() => {
    if (preference !== 'system' || typeof window === 'undefined') return;
    const onChange = () => {
      const next = resolveLanguage('system');
      setLanguage((prev) => {
        if (prev !== next) {
          void applyLanguage(next);
          void queryClient.invalidateQueries();
        }
        return next;
      });
    };
    window.addEventListener('languagechange', onChange);
    return () => window.removeEventListener('languagechange', onChange);
  }, [preference, queryClient]);

  const setPreference = useCallback(
    (next: LanguagePreference) => {
      savePreference(next);
      setPreferenceState(next);
      const nextLanguage = resolveLanguage(next);
      if (nextLanguage !== language) {
        void applyLanguage(nextLanguage);
        setLanguage(nextLanguage);
        void queryClient.invalidateQueries();
      }
    },
    [language, queryClient],
  );

  const value = useMemo(
    () => ({ preference, language, setPreference }),
    [preference, language, setPreference],
  );

  return <LanguageContext.Provider value={value}>{children}</LanguageContext.Provider>;
}

// eslint-disable-next-line react-refresh/only-export-components
export function useLanguage(): LanguageContextValue {
  const ctx = useContext(LanguageContext);
  if (!ctx) throw new Error('useLanguage must be used within LanguageProvider');
  return ctx;
}
