import { useMemo, useState, type CSSProperties } from 'react';
import { Alert, App, Button, DatePicker, Drawer, Dropdown, Grid, Table, Tree, Typography, theme } from 'antd';
import type { TreeDataNode } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { CalendarOutlined, EllipsisOutlined, PlusOutlined, ReloadOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import dayjs from 'dayjs';
import { useTranslation } from 'react-i18next';
import { useSearchParams } from 'react-router-dom';
import { api } from '../api/endpoints';
import { getErrorMessage } from '../api/errors';
import { operationKindKeys } from '../api/labels';
import { AccountDomain, OperationKind, type Transaction } from '../api/types';
import { CurrencyOperationModal, isCurrencyOperationKind } from '../components/CurrencyOperationModal';
import { ExpenseFormModal } from '../components/ExpenseFormModal';
import { GuidedOperationModal } from '../components/GuidedOperationModal';
import { MoneyText } from '../components/MoneyText';
import { PeriodRangePicker, type PeriodRange } from '../components/PeriodRangePicker';
import { getCalendarPeriod } from '../components/periodRange';
import { ProfitFormModal } from '../components/ProfitFormModal';
import { ReportTree } from '../components/ReportTree';
import { useInvalidateLedger } from '../hooks/useInvalidateLedger';
import { getFormatLocale } from '../i18n/language';
import { datePickerFormat, formatDate, isInPeriod, toDateOnly } from '../utils/format';
import { getGuidedAccountIds, getGuidedOperationDomain, type GuidedOperationKind } from '../utils/guidedOperations';
import './LedgerPage.css';

function parseDate(value: string | null) {
  if (!value || !/^\d{4}-\d{2}-\d{2}$/.test(value)) return undefined;
  const date = dayjs(value);
  return date.isValid() && toDateOnly(date) === value ? date : undefined;
}

const ALL_KEY = 'all';

export function LedgerPage({ kind }: { kind: 'expenses' | 'profits' | 'currency' | 'deposits' | 'liabilities' }) {
  const expense = kind === 'expenses';
  const profit = kind === 'profits';
  const currency = kind === 'currency';
  const simple = expense || profit;
  const { t } = useTranslation();
  const { message, modal } = App.useApp();
  const { token } = theme.useToken();
  const screens = Grid.useBreakpoint();
  const invalidate = useInvalidateLedger();
  const [params, setParams] = useSearchParams();
  const [drawerOpen, setDrawerOpen] = useState(false);
  const [modalOpen, setModalOpen] = useState(false);
  const [editing, setEditing] = useState<Transaction | null>(null);
  const rangeStart = parseDate(params.get('start'));
  const rangeEnd = parseDate(params.get('end'));
  const parsedDay = parseDate(params.get('day'));
  const range: PeriodRange = rangeStart && rangeEnd && !rangeStart.isAfter(rangeEnd)
    ? [rangeStart, rangeEnd]
    : params.get('period') === ALL_KEY ? null : getCalendarPeriod('currentMonth', parsedDay);
  const start = range?.[0] ? toDateOnly(range[0]) : undefined;
  const end = range?.[1] ? toDateOnly(range[1]) : undefined;
  const day = parsedDay && isInPeriod(toDateOnly(parsedDay), start, end) ? toDateOnly(parsedDay) : undefined;

  const selectDay = (nextDay?: string) => {
    setDrawerOpen(false);
    if (nextDay) setMonthExpansion((previous) => ({ ...previous, [nextDay.slice(0, 7)]: true }));
    if (day === nextDay) return;
    const next = new URLSearchParams(params);
    if (nextDay) next.set('day', nextDay);
    else next.delete('day');
    setParams(next);
  };

  const changeRange = (nextRange: PeriodRange) => {
    const next = new URLSearchParams(params);
    const nextStart = nextRange?.[0] ? toDateOnly(nextRange[0]) : undefined;
    const nextEnd = nextRange?.[1] ? toDateOnly(nextRange[1]) : undefined;
    if (nextStart && nextEnd) {
      next.delete('period');
      next.set('start', nextStart);
      next.set('end', nextEnd);
    } else {
      next.set('period', ALL_KEY);
      next.delete('start');
      next.delete('end');
    }
    if (!day || !isInPeriod(day, nextStart, nextEnd)) next.delete('day');
    if (next.toString() !== params.toString()) setParams(next);
  };

  const accountsQuery = useQuery({ queryKey: ['accounts'], queryFn: api.getAccounts });
  const transactionsQuery = useQuery({ queryKey: ['transactions'], queryFn: api.getTransactions });
  const accounts = useMemo(() => accountsQuery.data ?? [], [accountsQuery.data]);
  const accountMap = useMemo(() => new Map(accounts.map((account) => [account.id, account])), [accounts]);
  const guidedIds = (tx: Transaction) => getGuidedAccountIds(tx, tx.operationKind as GuidedOperationKind);
  const articleOf = (tx: Transaction) => accountMap.get(simple
    ? (expense ? tx.creditAccountId : tx.debitAccountId) : guidedIds(tx).articleId);
  const entries = useMemo(() => (transactionsQuery.data ?? [])
    .filter((tx) => isInPeriod(tx.date, start, end) && (currency ? isCurrencyOperationKind(tx.operationKind)
      : simple ? tx.operationKind === OperationKind.None &&
        accountMap.get(expense ? tx.creditAccountId : tx.debitAccountId)?.domain ===
          (expense ? AccountDomain.Expense : AccountDomain.Profit)
      : getGuidedOperationDomain(tx.operationKind) === kind))
    .sort((a, b) => b.date.localeCompare(a.date) || b.id - a.id),
  [transactionsQuery.data, accountMap, expense, simple, currency, kind, start, end]);

  const [monthExpansion, setMonthExpansion] = useState<Record<string, boolean>>({});
  const months = useMemo(() => {
    const days = new Set(entries.map((tx) => tx.date.slice(0, 10)));
    if (day) days.add(day);
    const groups = new Map<string, string[]>();
    for (const date of [...days].sort().reverse()) {
      const month = date.slice(0, 7);
      const dates = groups.get(month) ?? [];
      dates.push(date);
      groups.set(month, dates);
    }
    return [...groups];
  }, [entries, day]);
  const monthFormat = new Intl.DateTimeFormat(getFormatLocale(), { month: 'long', year: 'numeric' });
  const activeMonth = day?.slice(0, 7);
  const calendarTree: TreeDataNode[] = [
    { key: ALL_KEY, title: t('ledger.allDates'), isLeaf: true },
    ...months.map(([month, days]): TreeDataNode => ({
      key: month,
      title: monthFormat.format(dayjs(`${month}-01`).toDate()),
      selectable: false,
      children: days.map((date) => ({ key: date, title: formatDate(date), isLeaf: true })),
    })),
  ];
  const expandedKeys = months.filter(([month], index) =>
    monthExpansion[month] ?? (month === activeMonth || index === 0)).map(([month]) => month);
  const calendar = (
    <div className="hb-ledger-calendar">
      <DatePicker
        aria-label={t('ledger.chooseDate')}
        placeholder={t('ledger.chooseDate')}
        value={day ? dayjs(day) : null}
        format={datePickerFormat()}
        disabledDate={(date) => !isInPeriod(toDateOnly(date), start, end)}
        onChange={(date) => selectDay(date ? toDateOnly(date) : undefined)}
      />
      <Tree
        aria-label={t('ledger.dates')}
        treeData={calendarTree}
        showLine
        blockNode
        expandAction="click"
        expandedKeys={expandedKeys}
        selectedKeys={[day ?? ALL_KEY]}
        onExpand={(_, info) => setMonthExpansion((previous) => ({ ...previous, [String(info.node.key)]: info.expanded }))}
        onSelect={(keys) => {
          const key = keys[0];
          if (key !== undefined) selectDay(key === ALL_KEY ? undefined : String(key));
        }}
      />
    </div>
  );

  const confirmDelete = (tx: Transaction) => modal.confirm({
    title: simple ? t(`${kind}.deleteConfirm`, { name: articleOf(tx)?.name ?? '-', date: formatDate(tx.date) })
      : t('transactions.deleteConfirm', { date: formatDate(tx.date), amount: tx.amount }),
    okText: t('common.delete'),
    cancelText: t('common.cancel'),
    okButtonProps: { danger: true },
    onOk: async () => {
      try {
        await api.deleteTransaction(tx.id);
      } catch (error) {
        message.error(getErrorMessage(error));
        return;
      }
      message.success(t(simple ? `${kind}.deleted` : 'transactions.deleted'));
      await invalidate();
    },
  });

  const columns: ColumnsType<Transaction> = [
    { title: t('transactions.date'), dataIndex: 'date', width: 110, render: (date: string) => formatDate(date) },
    ...(expense ? [{
      title: t('expenses.group'), key: 'group',
      render: (_: unknown, tx: Transaction) => accountMap.get(articleOf(tx)?.parentAccountId ?? -1)?.name ?? '-',
    }] : []),
    ...(!simple ? [{ title: t('transactions.kind'), key: 'kind', render: (_: unknown, tx: Transaction) => t(operationKindKeys[tx.operationKind]) }] : []),
    ...(!currency ? [{
      title: t(simple ? `${kind}.article` : kind === 'deposits' ? 'guidedOperations.deposit' : 'transactions.counterparty'),
      key: 'article', render: (_: unknown, tx: Transaction) => articleOf(tx)?.name ?? tx.counterpartyName ?? '-',
    }, {
      title: t(simple ? `${kind}.amount` : 'transactions.amount'), dataIndex: 'amount', align: 'right', width: 130,
      render: (amount: number, tx) => (
        <MoneyText value={amount} code={accountMap.get(simple
          ? (expense ? tx.debitAccountId : tx.creditAccountId) : guidedIds(tx).currencyId)?.currencyCode} />
      ),
    } satisfies ColumnsType<Transaction>[number]] : [
      { title: t('currency.give'), key: 'give', align: 'right', render: (_: unknown, tx: Transaction) => (
        <MoneyText value={tx.operationKind === OperationKind.Sale ? tx.quantity : tx.amount} code={accountMap.get(tx.debitAccountId)?.currencyCode} />
      ) },
      { title: t('currency.receive'), key: 'receive', align: 'right', render: (_: unknown, tx: Transaction) => (
        <MoneyText value={tx.operationKind === OperationKind.Sale ? tx.amount : tx.quantity} code={accountMap.get(tx.creditAccountId)?.currencyCode} />
      ) },
    ] satisfies ColumnsType<Transaction>),
    {
      key: 'actions', width: 48, align: 'center', render: (_, tx) => (
        <Dropdown trigger={['click']} menu={{
          items: [{ key: 'edit', label: t('common.edit') }, { key: 'delete', label: t('common.delete'), danger: true }],
          onClick: ({ key }) => {
            if (key === 'delete') return void confirmDelete(tx);
            setEditing(tx);
            setModalOpen(true);
          },
        }}>
          <Button type="text" icon={<EllipsisOutlined />} aria-label={t('common.actions')} />
        </Dropdown>
      ),
    },
  ];
  const formProps = { open: modalOpen, editing, accounts, initialDate: day, onClose: () => setModalOpen(false) };

  return (
    <section className="hb-ledger" style={{
      '--hb-ledger-border': token.colorBorderSecondary,
      '--hb-ledger-surface': token.colorBgContainer,
      '--hb-ledger-strip': token.colorFillAlter,
    } as CSSProperties}>
      <header className="hb-ledger-header">
        <Typography.Title level={3}>{t(`nav.${kind}`)}</Typography.Title>
        <div className="hb-toolbar">
          <Button type="primary" icon={<PlusOutlined />} disabled={!accountsQuery.isSuccess} onClick={() => {
            setEditing(null);
            setModalOpen(true);
          }}>{t(simple ? `${kind}.add` : currency ? 'currency.addOperation'
            : kind === 'deposits' ? 'guidedOperations.addDeposit' : 'guidedOperations.addLiability')}</Button>
          <Button icon={<ReloadOutlined />} onClick={() => void invalidate()}>{t('common.refresh')}</Button>
        </div>
      </header>
      <div className="hb-ledger-filters hb-toolbar">
        <PeriodRangePicker value={range} onChange={changeRange} ariaLabel={t('reports.period')} />
        <Button className="hb-ledger-date-trigger" icon={<CalendarOutlined />} onClick={() => setDrawerOpen(true)}>
          {day ? formatDate(day) : t('ledger.chooseDate')}
        </Button>
      </div>
      {(accountsQuery.isError || transactionsQuery.isError) && (
        <Alert type="error" showIcon title={getErrorMessage(accountsQuery.error ?? transactionsQuery.error)} />
      )}
      <div className="hb-ledger-workspace">
        <aside className="hb-ledger-sidebar" aria-label={t('ledger.dates')}>
          <h2 className="hb-ledger-strip">{t('ledger.dates')}</h2>
          {screens.md !== false ? calendar : null}
        </aside>
        <div className="hb-ledger-detail">
          <h2 className="hb-ledger-strip">{day ? t('ledger.entriesOn', { date: formatDate(day) })
            : t(simple ? `${kind}.listTitle` : 'ledger.listTitle')}</h2>
          <Table<Transaction>
            key={`${start ?? ''}/${end ?? ''}/${day ?? ''}`}
            rowKey="id"
            size="small"
            columns={columns}
            dataSource={day ? entries.filter((tx) => tx.date.slice(0, 10) === day) : entries}
            loading={accountsQuery.isPending || transactionsQuery.isPending}
            pagination={{ pageSize: 10, showSizeChanger: false, hideOnSinglePage: true }}
            locale={{ emptyText: t('common.noData') }}
            scroll={{ x: expense || !simple ? 560 : 430 }}
          />
          <div className="hb-ledger-totals">
            <h2 className="hb-ledger-strip">{t('ledger.totals')}</h2>
            <ReportTree rootPath={kind} start={day ?? start} end={day ?? end} />
          </div>
        </div>
      </div>
      {screens.md === false && (
        <Drawer open={drawerOpen} onClose={() => setDrawerOpen(false)} title={t('ledger.dates')} size="default">
          {calendar}
        </Drawer>
      )}
      {kind === 'expenses' ? <ExpenseFormModal {...formProps} />
        : kind === 'profits' ? <ProfitFormModal {...formProps} />
          : kind === 'currency' ? <CurrencyOperationModal {...formProps} />
            : <GuidedOperationModal domain={kind} {...formProps} />}
    </section>
  );
}
