import '../test/setup';
import { describe, expect, it } from 'vitest';
import dayjs from 'dayjs';
import i18n from './index';
import ru from './locales/ru.json';
import en from './locales/en.json';
import {
  LANGUAGE_STORAGE_KEY,
  applyLanguage,
  detectBrowserLanguage,
  getStoredPreference,
  resolveLanguage,
  savePreference,
} from './language';

function flatten(value: unknown, prefix = ''): Record<string, string> {
  const result: Record<string, string> = {};
  if (typeof value === 'string') {
    result[prefix] = value;
    return result;
  }
  if (value && typeof value === 'object') {
    for (const [key, child] of Object.entries(value as Record<string, unknown>)) {
      const next = prefix ? `${prefix}.${key}` : key;
      Object.assign(result, flatten(child, next));
    }
  }
  return result;
}

function placeholders(value: string): string[] {
  return [...value.matchAll(/{{\s*([\w.]+)\s*}}/g)].map((match) => match[1]).sort();
}

describe('i18n resources', () => {
  const ruFlat = flatten(ru);
  const enFlat = flatten(en);

  it('has identical key sets in Russian and English', () => {
    expect(Object.keys(enFlat).sort()).toEqual(Object.keys(ruFlat).sort());
  });

  it('has no empty translations and matching interpolation placeholders', () => {
    for (const key of Object.keys(ruFlat)) {
      expect(ruFlat[key].trim().length, `ru:${key}`).toBeGreaterThan(0);
      expect(enFlat[key].trim().length, `en:${key}`).toBeGreaterThan(0);
      expect(placeholders(enFlat[key]), key).toEqual(placeholders(ruFlat[key]));
    }
  });

  it('uses the HomeBuh brand in English', () => {
    expect(ruFlat['app.title']).toBe('Домашняя бухгалтерия HB');
    expect(enFlat['app.title']).toBe('HomeBuh');
  });
});

describe('language resolution', () => {
  it('uses explicit preference over browser languages', () => {
    expect(resolveLanguage('ru', ['en-US'])).toBe('ru');
    expect(resolveLanguage('en', ['ru-RU'])).toBe('en');
  });

  it('resolves system preference from the first supported browser language', () => {
    expect(resolveLanguage('system', ['en-US', 'ru-RU'])).toBe('en');
    expect(resolveLanguage('system', ['de-DE', 'ru-RU'])).toBe('ru');
    expect(resolveLanguage('system', ['fr-FR'])).toBe('ru');
    expect(detectBrowserLanguage(undefined, 'en-GB')).toBe('en');
    expect(detectBrowserLanguage([], 'de-DE')).toBe('ru');
  });

  it('persists preference in localStorage', () => {
    expect(getStoredPreference()).toBe('system');
    savePreference('en');
    expect(window.localStorage.getItem(LANGUAGE_STORAGE_KEY)).toBe('en');
    expect(getStoredPreference()).toBe('en');
    savePreference('system');
    expect(getStoredPreference()).toBe('system');
  });

  it('applies language to i18n, dayjs and document', async () => {
    await applyLanguage('en');
    expect(i18n.t('nav.expenses')).toBe('Expenses');
    expect(dayjs.locale()).toBe('en');
    expect(document.documentElement.lang).toBe('en');

    await applyLanguage('ru');
    expect(i18n.t('nav.expenses')).toBe('Расходы');
    expect(dayjs.locale()).toBe('ru');
    expect(document.documentElement.lang).toBe('ru');
  });
});
