import type { OlapExport } from '../api/types';

function quoteText(text: string): string {
  // Check past ignorable prefixes and recognize full-width formula characters without changing the source text.
  if (/^[\s\p{Cc}\p{Cf}]*[=+@\-\t\r\n]/u.test(text.normalize('NFKC'))) {
    text = `'${text}`;
  }
  return `"${text.replaceAll('"', '""')}"`;
}

export function toOlapCsv(data: OlapExport, dataField: string): string {
  const lines = [[...data.rowFields, ...data.columnFields, ...data.pageFields, dataField].map(quoteText).join(',')];
  for (const row of data.rows) {
    if (!Number.isFinite(row.value)) throw new TypeError('Invalid OLAP numeric value');
    lines.push([
      ...data.rowFields.map((_, index) => quoteText(row.rowHeaders[index] ?? '')),
      ...data.columnFields.map((_, index) => quoteText(row.columnHeaders[index] ?? '')),
      ...data.pageFields.map((_, index) => quoteText(row.pageHeaders[index] ?? '')),
      String(row.value),
    ].join(','));
  }
  return `\uFEFF${lines.join('\r\n')}\r\n`;
}

export function downloadOlapCsv(code: string, data: OlapExport, dataField: string): void {
  const blob = new Blob([toOlapCsv(data, dataField)], { type: 'text/csv;charset=utf-8' });
  const url = URL.createObjectURL(blob);
  const link = document.createElement('a');
  try {
    link.href = url;
    link.download = `olap-${code.replace(/[^a-zA-Z0-9_-]/g, '_')}.csv`;
    document.body.append(link);
    link.click();
  } finally {
    link.remove();
    window.setTimeout(() => URL.revokeObjectURL(url), 1000);
  }
}
