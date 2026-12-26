import '../test/setup';
import { describe, expect, it } from 'vitest';
import { parseAmountExpression } from './amountExpression';
import { formatAmountInput } from './format';

function valueOf(text: string): string {
  const parsed = parseAmountExpression(text);
  expect(parsed.ok, `Expression should be valid: [${text}]`).toBe(true);
  return parsed.ok ? parsed.value : '';
}

describe('amount expressions', () => {
  it('computes simple expressions with exact decimal arithmetic', () => {
    expect(valueOf('123*2')).toBe('246');
    expect(valueOf('12+56-5')).toBe('63');
    expect(valueOf('(10+5)*2')).toBe('30');
    expect(valueOf('100/4')).toBe('25');
    expect(valueOf('10/3')).toBe('3.3333');
    expect(valueOf('1,5*2')).toBe('3');
    expect(valueOf('1.5*2')).toBe('3');
    expect(valueOf(' 12 + 3 * 4 ')).toBe('24');
    expect(valueOf('10-12+5')).toBe('3');
    expect(valueOf('+5+5')).toBe('10');
    expect(valueOf('100/(2+3)')).toBe('20');
    expect(valueOf('.5*2')).toBe('1');
    expect(valueOf('10.00015-10')).toBe('0.0002');
    expect(valueOf('1000000000000+0.0001')).toBe('1000000000000.0001');
    expect(valueOf('99999999999999.9999+0')).toBe('99999999999999.9999');
  });

  it('parses plain numbers with up to four decimals and reports no operation', () => {
    expect(parseAmountExpression('12')).toEqual({ ok: true, value: '12', hasOperation: false });
    expect(parseAmountExpression('12.')).toEqual({ ok: true, value: '12', hasOperation: false });
    expect(parseAmountExpression('12,')).toEqual({ ok: true, value: '12', hasOperation: false });
    expect(parseAmountExpression('12,5')).toEqual({ ok: true, value: '12.5', hasOperation: false });
    expect(parseAmountExpression('12.3456')).toEqual({ ok: true, value: '12.3456', hasOperation: false });
    const rounded = parseAmountExpression('12.34567*1');
    expect(rounded).toEqual({ ok: true, value: '12.3457', hasOperation: true });
    expect(parseAmountExpression('12.34567')).toEqual({ ok: false, error: 'invalid' });
  });

  it('reports empty input separately', () => {
    expect(parseAmountExpression(null)).toEqual({ ok: false, error: 'empty' });
    expect(parseAmountExpression('')).toEqual({ ok: false, error: 'empty' });
    expect(parseAmountExpression('   ')).toEqual({ ok: false, error: 'empty' });
  });

  it('reports non-positive results', () => {
    expect(parseAmountExpression('0')).toEqual({ ok: false, error: 'positive' });
    expect(parseAmountExpression('-5')).toEqual({ ok: false, error: 'positive' });
    expect(parseAmountExpression('5-5')).toEqual({ ok: false, error: 'positive' });
  });

  it('rejects invalid expressions', () => {
    const invalid = [
      'abc',
      '.',
      ',',
      '1/0',
      '1/(2-2)',
      '1+',
      '12+',
      '*2',
      '12+abc',
      '(1+2',
      '1+2)',
      '1..2',
      '1,2,3',
      '999999999999999999999999*999999999999999999999999',
      `${'('.repeat(40)}1${')'.repeat(40)}`,
      '1'.repeat(257),
    ];
    for (const text of invalid) {
      expect(parseAmountExpression(text), `Expression should be invalid: [${text}]`).toEqual({
        ok: false,
        error: 'invalid',
      });
    }
  });
});

describe('formatAmountInput', () => {
  it('formats without grouping and with up to four decimals', () => {
    expect(formatAmountInput(10, 'en-US')).toBe('10');
    expect(formatAmountInput(12.5, 'en-US')).toBe('12.5');
    expect(formatAmountInput(12.3457, 'ru-RU')).toBe('12,3457');
    expect(formatAmountInput('1000000000000.0001', 'en-US')).toBe('1000000000000.0001');
    expect(formatAmountInput('1000000000000.0001', 'ru-RU')).toBe('1000000000000,0001');
  });
});
