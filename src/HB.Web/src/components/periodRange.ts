import dayjs, { type Dayjs } from 'dayjs';

export const calendarPeriods = [
  'currentMonth',
  'previousMonth',
  'currentQuarter',
  'previousQuarter',
  'currentYear',
  'previousYear',
] as const;

type CalendarPeriod = (typeof calendarPeriods)[number];

export function getCalendarPeriod(period: CalendarPeriod, today = dayjs()): [Dayjs, Dayjs] {
  const months = period.endsWith('Month') ? 1 : period.endsWith('Quarter') ? 3 : 12;
  const start = today.startOf('month').subtract(
    (today.month() % months) + (period.startsWith('previous') ? months : 0),
    'month',
  );
  return [start, start.add(months, 'month').subtract(1, 'day')];
}
