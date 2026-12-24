import { DownOutlined } from '@ant-design/icons';
import { Button, DatePicker, Dropdown, Flex } from 'antd';
import type { Dayjs } from 'dayjs';
import { useRef, type ComponentRef } from 'react';
import { useTranslation } from 'react-i18next';
import { datePickerFormat } from '../utils/format';
import { calendarPeriods, getCalendarPeriod } from './periodRange';

export type PeriodRange = [Dayjs | null, Dayjs | null] | null;

interface PeriodRangePickerProps {
  value: PeriodRange;
  onChange: (value: PeriodRange) => void;
  ariaLabel?: string;
}

export function PeriodRangePicker({ value, onChange, ariaLabel }: PeriodRangePickerProps) {
  const { t } = useTranslation();
  const rangePicker = useRef<ComponentRef<typeof DatePicker.RangePicker>>(null);

  return (
    <Flex gap={8} wrap style={{ minWidth: 0, maxWidth: '100%' }}>
      <Dropdown
        trigger={['click']}
        autoFocus
        menu={{
          items: [
            ...calendarPeriods.map((period) => ({
              key: period,
              label: t(`period.${period}`),
              onClick: () => onChange(getCalendarPeriod(period)),
            })),
            { key: 'allTime', label: t('period.allTime'), onClick: () => onChange(null) },
            {
              key: 'custom',
              label: t('period.custom'),
              onClick: () => requestAnimationFrame(() => rangePicker.current?.focus()),
            },
          ],
        }}
      >
        <Button icon={<DownOutlined aria-hidden />} iconPlacement="end" aria-haspopup="menu">
          {t('period.presets')}
        </Button>
      </Dropdown>
      <DatePicker.RangePicker
        ref={rangePicker}
        value={value}
        onChange={(dates) => {
          if (!dates || !dates[0] || !dates[1]) {
            onChange(null);
            return;
          }
          onChange([dates[0], dates[1]]);
        }}
        format={datePickerFormat()}
        allowEmpty={[true, true]}
        aria-label={ariaLabel}
        style={{ maxWidth: '100%' }}
      />
    </Flex>
  );
}
