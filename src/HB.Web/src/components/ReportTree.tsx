import { useState } from 'react';
import { Alert, Empty, Spin, Tree } from 'antd';
import type { TreeDataNode } from 'antd';
import { queryOptions, useQueries, useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { getErrorMessage } from '../api/errors';
import { apiFetch } from '../api/http';
import type { ReportNode } from '../api/types';
import { useAuth } from '../auth/AuthContext';
import { useLanguage } from '../i18n/LanguageContext';
import { formatAmount } from '../utils/format';

interface ReportTreeProps {
  rootPath: string | null;
  start?: string;
  end?: string;
}

type ReportScope = readonly [
  tablespace: string | null,
  language: string,
  rootPath: string | null,
  start?: string,
  end?: string,
];

function reportQuery(scope: ReportScope, branchPath: string | null = null) {
  const [tablespace, language, rootPath, start, end] = scope;
  return queryOptions({
    queryKey: ['report', ...scope, branchPath],
    queryFn: ({ signal }) => {
      const params = new URLSearchParams();
      const path = branchPath ?? rootPath;
      if (path) params.set('path', path);
      if (start) params.set('start', start);
      if (end) params.set('end', end);
      // Bind request headers to the cache scope, even during invalidation or an auth retry.
      const headers: Record<string, string> = { 'Accept-Language': language };
      if (tablespace) headers['X-Hb-Tablespace'] = tablespace;
      const suffix = params.size ? `?${params}` : '';
      return apiFetch<ReportNode[]>(`/api/report${suffix}`, { signal, headers, tablespace: false });
    },
  });
}

function renderTitle(node: ReportNode) {
  return (
    <div className="hb-tree-node">
      <span>{node.name}</span>
      {node.sum !== null && node.sum !== undefined ? (
        <span className="hb-tree-sum">{formatAmount(node.sum)}</span>
      ) : null}
    </div>
  );
}

export function ReportTree({ rootPath, start, end }: ReportTreeProps) {
  const { tablespace } = useAuth();
  const { language } = useLanguage();
  const scope: ReportScope = [tablespace, language, rootPath, start, end];
  return <ScopedReportTree key={JSON.stringify(scope)} scope={scope} />;
}

function ScopedReportTree({ scope }: { scope: ReportScope }) {
  const { t } = useTranslation();
  const [expandedPaths, setExpandedPaths] = useState<string[]>([]);
  const query = useQuery(reportQuery(scope));
  const rootNodes = query.data;

  const branchQueries = useQueries({ queries: expandedPaths.map((path) => reportQuery(scope, path)) });
  const branches = new Map(expandedPaths.map((path, index) => [path, branchQueries[index]]));
  const reachable = new Set<string>();
  const buildTree = (nodes: ReportNode[], prefix: string): TreeDataNode[] =>
    nodes.map((node, index) => {
      const key = node.path || `${prefix}${index}`;
      const expandable = node.hasChildren && Boolean(node.path);
      const branch = expandable ? branches.get(node.path) : undefined;
      if (branch) reachable.add(node.path);
      return {
        key,
        title: (
          <>
            {renderTitle(node)}
            {branch?.isPending && <Spin size="small" />}
            {branch?.isError && <span role="alert">{getErrorMessage(branch.error)}</span>}
          </>
        ),
        isLeaf: !expandable,
        children: branch?.data ? buildTree(branch.data, `${key}/`) : undefined,
      };
    });
  const treeData = buildTree(rootNodes ?? [], `${scope[2] ?? 'root'}/`);
  // Keep the last successful data on refetch; only drop expansions outside the current tree.
  if (rootNodes && reachable.size !== expandedPaths.length) {
    setExpandedPaths(expandedPaths.filter((path) => reachable.has(path)));
  }

  if (query.isPending) {
    return (
      <div className="hb-center-block">
        <Spin />
      </div>
    );
  }
  if (query.isError && !rootNodes) {
    return <Alert type="error" showIcon message={getErrorMessage(query.error)} />;
  }
  if (!rootNodes || rootNodes.length === 0) {
    return <Empty description={t('reports.empty')} />;
  }

  return (
    <>
      {query.isError && <Alert type="error" showIcon message={getErrorMessage(query.error)} />}
      <Tree
        treeData={treeData}
        expandedKeys={expandedPaths}
        onExpand={(keys) => setExpandedPaths(keys.map(String))}
        showLine
        blockNode
      />
    </>
  );
}
