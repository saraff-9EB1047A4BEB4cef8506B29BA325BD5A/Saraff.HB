import dayjs from 'dayjs';
import 'dayjs/locale/ru';
import 'dayjs/locale/en';
import i18n, { type Language } from './index';

export type LanguagePreference = 'system' | 'ru' | 'en';

export const LANGUAGE_STORAGE_KEY = 'hb.lang';
export const DEFAULT_LANGUAGE: Language = 'ru';

export function getStoredPreference(): LanguagePreference {
  try {
    const raw = window.localStorage.getItem(LANGUAGE_STORAGE_KEY);
    return raw === 'ru' || raw === 'en' ? raw : 'system';
  } catch {
    return 'system';
  }
}

export function savePreference(preference: LanguagePreference): void {
  try {
    window.localStorage.setItem(LANGUAGE_STORAGE_KEY, preference);
  } catch {
    // storage may be unavailable; language still applies for the session
  }
}

export function detectBrowserLanguage(
  languages: readonly string[] | undefined,
  fallbackTag?: string,
): Language {
  const candidates = [...(languages ?? []), ...(fallbackTag ? [fallbackTag] : [])];
  for (const tag of candidates) {
    const lower = (tag ?? '').trim().toLowerCase();
    if (lower === 'ru' || lower.startsWith('ru-')) return 'ru';
    if (lower === 'en' || lower.startsWith('en-')) return 'en';
  }
  return DEFAULT_LANGUAGE;
}

export function resolveLanguage(
  preference: LanguagePreference,
  languages?: readonly string[],
  fallbackTag?: string,
): Language {
  if (preference === 'ru' || preference === 'en') return preference;
  const nav = typeof navigator !== 'undefined' ? navigator : undefined;
  const candidates = languages ?? nav?.languages;
  const fallback = fallbackTag ?? (languages === undefined ? nav?.language : undefined);
  return detectBrowserLanguage(candidates, fallback);
}

export async function applyLanguage(language: Language): Promise<void> {
  if (i18n.language !== language) {
    await i18n.changeLanguage(language);
  }
  dayjs.locale(language === 'en' ? 'en' : 'ru');
  if (typeof document !== 'undefined') {
    document.documentElement.lang = language;
  }
}

export function currentLanguageTag(): 'ru' | 'en' {
  return i18n.language === 'en' ? 'en' : 'ru';
}

export function getFormatLocale(): string {
  if (typeof navigator !== 'undefined' && navigator.language) {
    return navigator.language;
  }
  return 'ru-RU';
}
