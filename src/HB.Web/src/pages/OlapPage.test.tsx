import '../test/setup';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { beforeEach, expect, it, vi } from 'vitest';
import { apiFetch } from '../api/http';
import { HbOlapConsolidationFunction, HbOlapDetailLevel, type OlapExport, type OlapResult } from '../api/types';
import { getCalendarPeriod } from '../components/periodRange';
import { applyLanguage } from '../i18n/language';
import { toDateOnly } from '../utils/format';
import { downloadOlapCsv } from '../utils/olapCsv';
import { OlapPage } from './OlapPage';

vi.mock(import('../api/http'), async (importOriginal) => ({
  ...await importOriginal(),
  apiFetch: vi.fn(),
}));
vi.mock('../i18n/LanguageContext', () => ({ useLanguage: () => ({ language: 'en' }) }));
vi.mock('../utils/olapCsv', () => ({ downloadOlapCsv: vi.fn() }));

const report: OlapResult = {
  code: 'expenses', dimensionName: 'Expenses', detailLevel: HbOlapDetailLevel.Month,
  consolidationFunction: HbOlapConsolidationFunction.Sum, dataField: 'Amount',
  rowFields: ['Month'], columnFields: [], pageFields: [], rows: [],
};
const exportData: OlapExport = {
  rowFields: ['Month'], columnFields: ['Article'], pageFields: [],
  rows: [{ rowHeaders: ['2026-12'], columnHeaders: ['Food'], pageHeaders: [], value: -18 }],
};
const requests = vi.mocked(apiFetch);
const catalogUrl = `/api/olap?level=${HbOlapDetailLevel.Month}&catalog=true`;

beforeEach(async () => {
  vi.clearAllMocks();
  await applyLanguage('en');
});

function renderPage() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(<QueryClientProvider client={client}><OlapPage /></QueryClientProvider>);
}

it('uses only catalog metadata before download and allows retry after an export failure', async () => {
  const [start, end] = getCalendarPeriod('currentMonth').map(toDateOnly);
  const exportUrl = `/api/olap?level=${HbOlapDetailLevel.Month}&start=${start}&end=${end}&code=${report.code}&export=true`;
  let failExport!: (error: Error) => void;
  const pendingExport = new Promise<never>((_, reject) => { failExport = reject; });
  requests.mockResolvedValueOnce([report]).mockReturnValueOnce(pendingExport).mockResolvedValueOnce(exportData);
  renderPage();

  const download = screen.getByRole('button', { name: 'Download CSV' });
  expect(download).toBeDisabled();
  await screen.findByText('Expenses');
  expect(requests).toHaveBeenCalledExactlyOnceWith(catalogUrl);
  expect(screen.getAllByRole('combobox')).toEqual([screen.getByRole('combobox', { name: 'Report' })]);
  expect(screen.queryByRole('button', { name: 'Build' })).not.toBeInTheDocument();
  expect(screen.queryByRole('table')).not.toBeInTheDocument();

  fireEvent.click(download);
  await waitFor(() => expect(download).toBeDisabled());
  fireEvent.click(download);
  expect(requests.mock.calls).toEqual([[catalogUrl], [exportUrl]]);

  failExport(new Error('Export unavailable'));
  await screen.findByText('Could not export the OLAP report');
  expect(download).toBeEnabled();
  expect(downloadOlapCsv).not.toHaveBeenCalled();

  fireEvent.click(download);
  await waitFor(() => expect(downloadOlapCsv).toHaveBeenCalledExactlyOnceWith(report.code, exportData, 'Amount'));
  expect(screen.queryByText('Could not export the OLAP report')).not.toBeInTheDocument();
  expect(requests.mock.calls).toEqual([[catalogUrl], [exportUrl], [exportUrl]]);
});

it('exports the selected catalog report for the chosen period without fetching a preview', async () => {
  const profits = { ...report, code: 'profits', dimensionName: 'Profits', dataField: 'Income' };
  requests.mockResolvedValueOnce([report, profits]).mockResolvedValueOnce(exportData);
  const user = userEvent.setup();
  renderPage();

  await screen.findByText('Expenses');
  await user.click(screen.getByRole('combobox', { name: 'Report' }));
  await user.click(await screen.findByText('Profits'));
  await user.click(screen.getByRole('button', { name: 'Period presets' }));
  await user.click(await screen.findByRole('menuitem', { name: 'Previous month' }));
  expect(requests).toHaveBeenCalledExactlyOnceWith(catalogUrl);

  await user.click(screen.getByRole('button', { name: 'Download CSV' }));
  await waitFor(() => expect(downloadOlapCsv).toHaveBeenCalledExactlyOnceWith('profits', exportData, 'Income'));
  const [start, end] = getCalendarPeriod('previousMonth').map(toDateOnly);
  expect(requests.mock.calls).toEqual([
    [catalogUrl],
    [`/api/olap?level=${HbOlapDetailLevel.Month}&start=${start}&end=${end}&code=profits&export=true`],
  ]);
});
