interface MoneyTextProps {
  value: number | null | undefined;
  code?: string | null;
  className?: string;
  formatter?: (value: number) => string;
}

import { formatAmount } from '../utils/format';

export function MoneyText({ value, code, className, formatter }: MoneyTextProps) {
  if (value === null || value === undefined) return <span className={className}>—</span>;
  const formatted = (formatter ?? formatAmount)(value);
  return (
    <span className={className}>
      {formatted}
      {code ? ` ${code}` : ''}
    </span>
  );
}
