import { Alert, Button, Card, Col, Row, Table, Typography } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { ReloadOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../api/endpoints';
import { getErrorMessage } from '../api/errors';
import type { CurrencyBalance } from '../api/types';
import { MoneyText } from '../components/MoneyText';

export function BalancesPage() {
  const { t } = useTranslation();
  const balances = useQuery({ queryKey: ['balances'], queryFn: api.getBalances });

  const columns: ColumnsType<CurrencyBalance> = [
    { title: t('balances.currency'), dataIndex: 'currency', key: 'currency', width: 120 },
    {
      title: t('balances.amount'),
      dataIndex: 'amount',
      key: 'amount',
      align: 'right',
      render: (amount: number, record) => <MoneyText value={amount} code={record.currency} />,
    },
  ];

  return (
    <div className="hb-page">
      <div className="hb-toolbar">
        <Typography.Title level={3} style={{ margin: 0 }}>
          {t('nav.balances')}
        </Typography.Title>
        <Button
          icon={<ReloadOutlined />}
          loading={balances.isFetching}
          onClick={() => void balances.refetch()}
        >
          {t('common.refresh')}
        </Button>
      </div>
      {balances.error && <Alert type="error" showIcon title={getErrorMessage(balances.error)} />}
      <Row>
        <Col xs={24} lg={12}>
          <Card>
            <Table<CurrencyBalance>
              rowKey="currency"
              size="small"
              columns={columns}
              dataSource={balances.data ?? []}
              loading={balances.isPending}
              pagination={false}
              locale={{ emptyText: t('common.noData') }}
            />
          </Card>
        </Col>
      </Row>
    </div>
  );
}
