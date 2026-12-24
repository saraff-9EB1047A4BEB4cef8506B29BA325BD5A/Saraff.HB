import { useState } from 'react';
import { Alert, Button, Card, Select, Space, Typography } from 'antd';
import { useMutation, useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../api/endpoints';
import { getErrorMessage } from '../api/errors';
import { HbOlapDetailLevel } from '../api/types';
import { PeriodRangePicker, type PeriodRange } from '../components/PeriodRangePicker';
import { getCalendarPeriod } from '../components/periodRange';
import { useLanguage } from '../i18n/LanguageContext';
import { toDateOnly } from '../utils/format';
import { downloadOlapCsv } from '../utils/olapCsv';

export function OlapPage() {
  const { t } = useTranslation();
  const { language } = useLanguage();
  const [range, setRange] = useState<PeriodRange>(() => getCalendarPeriod('currentMonth'));
  const [selectedCode, setSelectedCode] = useState<string | undefined>();

  const start = range?.[0] ? toDateOnly(range[0]) : undefined;
  const end = range?.[1] ? toDateOnly(range[1]) : undefined;

  const catalogQuery = useQuery({
    queryKey: ['olapCatalog', language],
    queryFn: () => api.getOlapCatalog(HbOlapDetailLevel.Month),
  });
  const catalog = catalogQuery.data ?? [];
  const report = catalog.find((item) => item.code === selectedCode) ?? catalog[0];

  const exportMutation = useMutation({
    mutationFn: async (selection: {
      code: string;
      start?: string;
      end?: string;
      dataField: string;
    }) => {
      const { code, start, end, dataField } = selection;
      const data = await api.getOlapExport(HbOlapDetailLevel.Month, code, start, end);
      downloadOlapCsv(code, data, dataField);
    },
  });

  return (
    <div className="hb-page">
      <Typography.Title level={3} style={{ margin: 0 }}>
        {t('olap.title')}
      </Typography.Title>
      <Card>
        <div className="hb-toolbar">
          <PeriodRangePicker value={range} onChange={setRange} ariaLabel={t('olap.period')} />
          <Space>
            <Typography.Text>{t('olap.report')}</Typography.Text>
            <Select<string>
              aria-label={t('olap.report')}
              value={report?.code}
              onChange={setSelectedCode}
              loading={catalogQuery.isPending}
              placeholder={t('olap.reportRequired')}
              style={{ width: 280 }}
              options={catalog.map((item) => ({ value: item.code, label: item.dimensionName }))}
            />
          </Space>
          <Button
            type="primary"
            loading={exportMutation.isPending}
            disabled={!report || exportMutation.isPending}
            onClick={() => {
              if (!report || exportMutation.isPending) return;
              exportMutation.mutate({ code: report.code, start, end, dataField: report.dataField || t('olap.value') });
            }}
          >
            {t('olap.downloadCsv')}
          </Button>
        </div>
        {catalogQuery.isError ? <Alert type="error" showIcon title={getErrorMessage(catalogQuery.error)} /> : null}
        {exportMutation.isError ? (
          <Alert type="error" showIcon title={t('olap.exportError')} description={getErrorMessage(exportMutation.error)} />
        ) : null}
      </Card>
    </div>
  );
}
