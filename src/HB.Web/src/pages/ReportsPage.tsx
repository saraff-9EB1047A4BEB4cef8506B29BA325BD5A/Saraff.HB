import { useState } from 'react';
import { Card, Typography } from 'antd';
import { useTranslation } from 'react-i18next';
import { PeriodRangePicker, type PeriodRange } from '../components/PeriodRangePicker';
import { ReportTree } from '../components/ReportTree';
import { getCalendarPeriod } from '../components/periodRange';
import { toDateOnly } from '../utils/format';

export function ReportsPage() {
  const { t } = useTranslation();
  const [range, setRange] = useState<PeriodRange>(() => getCalendarPeriod('currentMonth'));
  const start = range?.[0] ? toDateOnly(range[0]) : undefined;
  const end = range?.[1] ? toDateOnly(range[1]) : undefined;

  return (
    <div className="hb-page">
      <Typography.Title level={3} style={{ margin: 0 }}>
        {t('reports.title')}
      </Typography.Title>
      <Card>
        <div className="hb-toolbar" style={{ marginBottom: 16 }}>
          <PeriodRangePicker value={range} onChange={setRange} ariaLabel={t('reports.period')} />
        </div>
        <ReportTree rootPath={null} start={start} end={end} />
      </Card>
    </div>
  );
}
