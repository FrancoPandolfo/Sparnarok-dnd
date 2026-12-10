import { describe, it, expect } from 'vitest';
import esTranslations from './es/translation.json';
import enTranslations from './en/translation.json';

function flattenKeys(obj: Record<string, unknown>, prefix = ''): string[] {
  const keys: string[] = [];
  for (const [key, value] of Object.entries(obj)) {
    const fullKey = prefix ? `${prefix}.${key}` : key;
    if (value && typeof value === 'object' && !Array.isArray(value)) {
      keys.push(...flattenKeys(value as Record<string, unknown>, fullKey));
    } else {
      keys.push(fullKey);
    }
  }
  return keys.sort();
}

describe('i18n translation parity (es <-> en)', () => {
  it('contains the exact same set of translation keys in Spanish and English', () => {
    const esKeys = flattenKeys(esTranslations);
    const enKeys = flattenKeys(enTranslations);

    expect(esKeys).toEqual(enKeys);
  });

  it('has non-empty string values for all translation keys in both locales', () => {
    const checkNonEmpty = (obj: Record<string, unknown>, locale: string, prefix = '') => {
      for (const [key, value] of Object.entries(obj)) {
        const fullKey = prefix ? `${prefix}.${key}` : key;
        if (value && typeof value === 'object' && !Array.isArray(value)) {
          checkNonEmpty(value as Record<string, unknown>, locale, fullKey);
        } else {
          expect(typeof value, `${locale}:${fullKey} must be a string`).toBe('string');
          expect((value as string).trim().length, `${locale}:${fullKey} must not be empty`).toBeGreaterThan(0);
        }
      }
    };

    checkNonEmpty(esTranslations, 'es');
    checkNonEmpty(enTranslations, 'en');
  });
});
