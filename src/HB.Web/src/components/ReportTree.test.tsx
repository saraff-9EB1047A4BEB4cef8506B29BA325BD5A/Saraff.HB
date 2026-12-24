import '../test/setup';
import { act, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { expect, it, vi } from 'vitest';
import { apiFetch } from '../api/http';
import type { ReportNode } from '../api/types';
import { ReportTree } from './ReportTree';

vi.mock(import('../api/http'), async (importOriginal) => ({
  ...await importOriginal(),
  apiFetch: vi.fn(),
}));
vi.mock('../auth/AuthContext', () => ({ useAuth: () => ({ tablespace: 'main' }) }));
vi.mock('../i18n/LanguageContext', () => ({ useLanguage: () => ({ language: 'en' }) }));

const request = vi.mocked(apiFetch);
const node = (path: string, name: string, hasChildren = false): ReportNode =>
  ({ path, name, hasChildren, sum: null });

function renderTree(start?: string) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const tree = (period?: string) => (
    <QueryClientProvider client={client}>
      <ReportTree rootPath={null} start={period} />
    </QueryClientProvider>
  );
  return { client, tree, ...render(tree(start)) };
}

function expand(name: string) {
  const switcher = screen.getByText(name).closest('.ant-tree-treenode')?.querySelector('.ant-tree-switcher');
  if (!switcher) throw new Error(`Missing switcher for ${name}`);
  fireEvent.click(switcher);
}

it('lazy-loads and refreshes expanded branches, then prunes nodes that no longer expand', async () => {
  request.mockReset();
  let version = 1;
  request.mockImplementation(async (url) => {
    const path = new URL(url, 'http://localhost').searchParams.get('path');
    if (path === 'group') return [node('detail', 'Detail', version < 3)];
    if (path === 'detail') return [node('item', `Item ${version}`)];
    return [node('group', `Group ${version}`, true)];
  });
  const { client } = renderTree();

  await screen.findByText('Group 1');
  expect(request).toHaveBeenCalledTimes(1);
  expand('Group 1');
  await screen.findByText('Detail');
  expect(request).toHaveBeenCalledTimes(2);
  expand('Detail');
  await screen.findByText('Item 1');

  const invalidate = () => act(() => client.invalidateQueries({ queryKey: ['report'] }));
  version = 2;
  await invalidate();
  await screen.findByText('Group 2');
  await screen.findByText('Item 2');

  version = 3;
  await invalidate();
  await waitFor(() => expect(screen.queryByText(/^Item /)).not.toBeInTheDocument());
  expect(screen.getByText('Detail')).toBeInTheDocument();

  version = 4;
  await invalidate();
  await screen.findByText('Group 4');
  expect(screen.queryByText(/^Item /)).not.toBeInTheDocument();
});

it('discards an old in-flight child response when the period changes', async () => {
  request.mockReset();
  let resolveOldChild!: (nodes: ReportNode[]) => void;
  const oldChild = new Promise<ReportNode[]>((resolve) => { resolveOldChild = resolve; });
  request.mockImplementation(async (url) => {
    const params = new URL(url, 'http://localhost').searchParams;
    const period = params.get('start');
    if (!params.has('path')) return [node('group', `Group ${period}`, true)];
    return period === '2026-01-01' ? oldChild : [node('item', 'New child')];
  });
  const { rerender, tree } = renderTree('2026-01-01');

  await screen.findByText('Group 2026-01-01');
  expand('Group 2026-01-01');
  await waitFor(() => expect(request).toHaveBeenCalledTimes(2));
  const oldSignal = request.mock.calls[1][1]?.signal;

  rerender(tree('2026-02-01'));
  await screen.findByText('Group 2026-02-01');
  expect(oldSignal?.aborted).toBe(true);
  expect(request).toHaveBeenCalledTimes(3);
  expand('Group 2026-02-01');
  await screen.findByText('New child');
  await act(async () => { resolveOldChild([node('item', 'Old child')]); });
  expect(screen.queryByText('Old child')).not.toBeInTheDocument();
  expect(screen.getByText('New child')).toBeInTheDocument();
});
