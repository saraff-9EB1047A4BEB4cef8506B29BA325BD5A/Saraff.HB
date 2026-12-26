import { describe, expect, it } from 'vitest';
import { serializeTransactionPayload } from './decimalJson';

describe('serializeTransactionPayload', () => {
  it('writes exact decimal fields as JSON number literals', () => {
    const body = serializeTransactionPayload({
      date: '2026-03-19T00:00:00',
      amount: '1000000000000.0001',
      quantity: '99999999999999.9999',
      amountText: 'ignored',
      quantityText: 'ignored',
      comment: 'test',
    });
    expect(body).toContain('"amount":1000000000000.0001');
    expect(body).toContain('"quantity":99999999999999.9999');
    expect(body).not.toContain('amountText');
    expect(body).not.toContain('quantityText');
  });

  it('accepts negative values and expands numeric exponents', () => {
    const body = serializeTransactionPayload({
      amount: 1e-7,
      quantity: -1,
    });
    expect(body).toContain('"amount":0.0000001');
    expect(body).toContain('"quantity":-1');
    expect(serializeTransactionPayload({ quantity: '-0.5' })).toContain('"quantity":-0.5');
  });

  it('rejects invalid decimal literals', () => {
    expect(() => serializeTransactionPayload({ amount: '1e3' })).toThrow('Invalid decimal amount');
    expect(() => serializeTransactionPayload({ amount: Number.NaN })).toThrow('Invalid decimal amount');
  });
});
