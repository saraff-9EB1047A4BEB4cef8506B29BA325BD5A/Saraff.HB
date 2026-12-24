import '../test/setup';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import dayjs from 'dayjs';
import { describe, expect, it, vi } from 'vitest';
import { applyLanguage } from '../i18n/language';
import { toDateOnly } from '../utils/format';
import { getCalendarPeriod } from './periodRange';
import { PeriodRangePicker, type PeriodRange } from './PeriodRangePicker';

describe('calendar periods', () => {
  it.each([
    ['currentMonth', '2024-02-01', '2024-02-29'],
    ['previousMonth', '2024-01-01', '2024-01-31'],
    ['currentQuarter', '2024-01-01', '2024-03-31'],
    ['previousQuarter', '2023-10-01', '2023-12-31'],
    ['currentYear', '2024-01-01', '2024-12-31'],
    ['previousYear', '2023-01-01', '2023-12-31'],
  ] as const)('resolves %s to inclusive date bounds', (period, start, end) => {
    expect(getCalendarPeriod(period, dayjs('2024-02-29T18:30:00')).map(toDateOnly)).toEqual([
      start,
      end,
    ]);
  });
});

describe('PeriodRangePicker', () => {
  it('applies presets and all time, and opens custom editing without changing the range', async () => {
    await applyLanguage('en');
    const user = userEvent.setup();
    const onChange = vi.fn<(range: PeriodRange) => void>();
    const currentMonth = getCalendarPeriod('currentMonth');
    render(<PeriodRangePicker value={currentMonth} onChange={onChange} />);

    const presets = screen.getByRole('button', { name: 'Period presets' });
    await user.click(presets);
    await user.click(await screen.findByRole('menuitem', { name: 'Previous month' }));
    expect(onChange.mock.lastCall?.[0]?.map((date) => date && toDateOnly(date))).toEqual(
      getCalendarPeriod('previousMonth', currentMonth[0]).map(toDateOnly),
    );

    await user.click(presets);
    await user.click(await screen.findByRole('menuitem', { name: 'All time' }));
    expect(onChange).toHaveBeenLastCalledWith(null);

    onChange.mockClear();
    await user.click(presets);
    await user.click(await screen.findByRole('menuitem', { name: 'Custom period' }));
    await waitFor(() => expect(screen.getAllByRole('textbox')[0]).toHaveFocus());
    expect(onChange).not.toHaveBeenCalled();
  });
});
