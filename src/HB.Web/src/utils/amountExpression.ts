import Decimal from 'decimal.js';

export type AmountExpressionError = 'empty' | 'invalid' | 'positive';
export type DecimalAmount = string;

export type AmountExpressionParseResult =
  | { ok: true; value: DecimalAmount; hasOperation: boolean }
  | { ok: false; error: AmountExpressionError };

const MAX_LENGTH = 256;
const MAX_DEPTH = 32;
const MAX_AMOUNT = new Decimal('100000000000000');
const MAX_DECIMAL = new Decimal('79228162514264337593543950335');
const AmountDecimal = Decimal.clone({
  precision: 28,
  rounding: Decimal.ROUND_HALF_EVEN,
  maxE: 29,
  minE: -29,
});

type ExactDecimal = Decimal;

class ExpressionParser {
  private pos = 0;
  hasOperation = false;

  constructor(private readonly source: string) {}

  parse(): ExactDecimal | null {
    const value = this.parseExpression(0);
    if (value === null) return null;
    this.skipWhitespace();
    return this.pos === this.source.length ? value : null;
  }

  private skipWhitespace() {
    while (this.pos < this.source.length && /\s/.test(this.source[this.pos])) {
      this.pos += 1;
    }
  }

  private checked(value: ExactDecimal): ExactDecimal | null {
    if (!value.isFinite() || value.abs().gt(MAX_DECIMAL)) return null;
    return value;
  }

  private parseExpression(depth: number): ExactDecimal | null {
    if (depth > MAX_DEPTH) return null;
    let value = this.parseTerm(depth);
    if (value === null) return null;
    while (true) {
      this.skipWhitespace();
      if (this.pos >= this.source.length) return value;
      const op = this.source[this.pos];
      if (op !== '+' && op !== '-') return value;
      this.pos += 1;
      this.hasOperation = true;
      const right = this.parseTerm(depth);
      if (right === null) return null;
      const next = this.checked(op === '+' ? value.plus(right) : value.minus(right));
      if (next === null) return null;
      value = next;
    }
  }

  private parseTerm(depth: number): ExactDecimal | null {
    let value = this.parseFactor(depth);
    if (value === null) return null;
    while (true) {
      this.skipWhitespace();
      if (this.pos >= this.source.length) return value;
      const op = this.source[this.pos];
      if (op !== '*' && op !== '/') return value;
      this.pos += 1;
      this.hasOperation = true;
      const right = this.parseFactor(depth);
      if (right === null) return null;
      if (op === '/' && right.isZero()) return null;
      const next = this.checked(op === '/' ? value.div(right) : value.times(right));
      if (next === null) return null;
      value = next;
    }
  }

  private parseFactor(depth: number): ExactDecimal | null {
    if (depth > MAX_DEPTH) return null;
    this.skipWhitespace();
    if (this.pos >= this.source.length) return null;
    const c = this.source[this.pos];
    if (c === '+' || c === '-') {
      this.pos += 1;
      this.hasOperation = true;
      const inner = this.parseFactor(depth + 1);
      if (inner === null) return null;
      return c === '-' ? inner.negated() : inner;
    }
    if (c === '(') {
      this.pos += 1;
      this.hasOperation = true;
      const inner = this.parseExpression(depth + 1);
      if (inner === null) return null;
      this.skipWhitespace();
      if (this.pos >= this.source.length || this.source[this.pos] !== ')') return null;
      this.pos += 1;
      return inner;
    }
    return this.parseNumber();
  }

  private parseNumber(): ExactDecimal | null {
    this.skipWhitespace();
    const start = this.pos;
    while (this.pos < this.source.length && this.isDigit(this.source[this.pos])) {
      this.pos += 1;
    }
    if (
      this.pos < this.source.length
      && (this.source[this.pos] === '.' || this.source[this.pos] === ',')
      && this.pos + 1 < this.source.length
      && this.isDigit(this.source[this.pos + 1])
    ) {
      this.pos += 1;
      while (this.pos < this.source.length && this.isDigit(this.source[this.pos])) {
        this.pos += 1;
      }
    }
    if (this.pos === start) return null;
    const token = this.source.slice(start, this.pos).replace(',', '.');
    const digits = token.replace('.', '').replace(/^0+/, '');
    if (digits.length > 29) return null;
    const fraction = token.includes('.') ? token.length - token.indexOf('.') - 1 : 0;
    if (fraction > 28) return null;
    try {
      const value = new AmountDecimal(token);
      return this.checked(value);
    } catch {
      return null;
    }
  }

  private isDigit(c: string): boolean {
    return c >= '0' && c <= '9';
  }
}

function canonicalDecimal(value: ExactDecimal): DecimalAmount {
  const fixed = value.toFixed();
  if (!fixed.includes('.')) return fixed;
  return fixed.replace(/0+$/, '').replace(/\.$/, '');
}

export function parseAmountExpression(text: string | null | undefined): AmountExpressionParseResult {
  if (text === null || text === undefined || text.trim().length === 0) {
    return { ok: false, error: 'empty' };
  }
  const source = text.trim();
  if (source.length > MAX_LENGTH) {
    return { ok: false, error: 'invalid' };
  }
  const parseSource = /^[0-9]+[.,]$/.test(source) ? source.slice(0, -1) : source;
  let parser: ExpressionParser;
  let raw: ExactDecimal | null;
  try {
    parser = new ExpressionParser(parseSource);
    raw = parser.parse();
  } catch {
    return { ok: false, error: 'invalid' };
  }
  if (raw === null || !raw.isFinite() || raw.abs().gt(MAX_DECIMAL)) {
    return { ok: false, error: 'invalid' };
  }
  if (!parser.hasOperation) {
    const match = /^(?:[0-9]+(?:[.,][0-9]*)?|[.,][0-9]+)$/.exec(source);
    const fraction = /[.,]([0-9]*)$/.exec(source)?.[1] ?? '';
    if (!match || fraction.length > 4) {
      return { ok: false, error: 'invalid' };
    }
  }
  let value: ExactDecimal;
  try {
    value = parser.hasOperation ? raw.toDecimalPlaces(4, Decimal.ROUND_HALF_UP) : raw;
  } catch {
    return { ok: false, error: 'invalid' };
  }
  if (value.lte(0)) {
    return { ok: false, error: 'positive' };
  }
  if (value.gte(MAX_AMOUNT)) {
    return { ok: false, error: 'invalid' };
  }
  return { ok: true, value: canonicalDecimal(value), hasOperation: parser.hasOperation };
}
