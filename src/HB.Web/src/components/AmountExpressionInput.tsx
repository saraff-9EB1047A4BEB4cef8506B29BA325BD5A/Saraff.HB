import { forwardRef, type ComponentRef } from 'react';
import { Input, type InputProps } from 'antd';
import { parseAmountExpression } from '../utils/amountExpression';
import { formatAmountInput } from '../utils/format';

export interface AmountExpressionInputProps
  extends Omit<InputProps, 'value' | 'onChange' | 'onBlur'> {
  value?: string | null;
  onChange?: (value: string) => void;
  onBlur?: () => void;
}

export const AmountExpressionInput = forwardRef<ComponentRef<typeof Input>, AmountExpressionInputProps>(
  function AmountExpressionInput({ value, onChange, onBlur, className, classNames, rootClassName, ...rest }, ref) {
    const handleBlur = () => {
      const text = value ?? '';
      const parsed = parseAmountExpression(text);
      if (parsed.ok && parsed.hasOperation) {
        onChange?.(formatAmountInput(parsed.value));
      }
      onBlur?.();
    };

    return (
      <Input
        {...rest}
        ref={ref}
        value={value ?? ''}
        onChange={(event) => onChange?.(event.target.value)}
        onBlur={handleBlur}
        inputMode="decimal"
        autoComplete="off"
        className={className}
        rootClassName={rootClassName ?? className}
        classNames={{ input: 'hb-amount-input', ...classNames }}
      />
    );
  },
);
