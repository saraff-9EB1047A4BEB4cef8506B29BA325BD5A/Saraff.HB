import Decimal from 'decimal.js';

const DECIMAL_FIELDS = new Set(['amount', 'quantity']);
const DECIMAL_LITERAL = /^-?\d+(?:\.\d+)?$/;

function decimalLiteral(value: unknown): string {
  if (typeof value === 'number') {
    if (!Number.isFinite(value)) throw new Error('Invalid decimal amount');
    return new Decimal(value).toFixed();
  }
  if (typeof value === 'string') {
    const text = value.trim();
    if (!DECIMAL_LITERAL.test(text)) throw new Error('Invalid decimal amount');
    return text;
  }
  throw new Error('Invalid decimal amount');
}

export function serializeTransactionPayload(payload: object): string {
  const entries = Object.entries(payload).filter(
    ([key, value]) => value !== undefined && key !== 'amountText' && key !== 'quantityText',
  );
  return `{${entries.map(([key, value]) => {
    const encoded = DECIMAL_FIELDS.has(key)
      ? decimalLiteral(value)
      : JSON.stringify(value);
    return `${JSON.stringify(key)}:${encoded}`;
  }).join(',')}}`;
}
