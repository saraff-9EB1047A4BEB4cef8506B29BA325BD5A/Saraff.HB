import { expect, it } from 'vitest';
import { toOlapCsv } from './olapCsv';

it('writes UTF-8 BOM, export axes in order, escaped text, and unformatted numbers', () => {
  expect(toOlapCsv({
    rowFields: ['\u041c\u0435\u0441\u044f\u0446', 'Day'],
    columnFields: ['Article'],
    pageFields: ['Currency'],
    rows: [
      { rowHeaders: ['2026-12'], columnHeaders: ['a,"b";c\r\nd'], pageHeaders: ['EUR'], value: -1234.56789 },
      { rowHeaders: ['2026-12', '31', 'extra'], columnHeaders: [], pageHeaders: ['EUR'], value: 0 },
    ],
  }, 'Amount')).toBe(
    '\uFEFF"\u041c\u0435\u0441\u044f\u0446","Day","Article","Currency","Amount"\r\n' +
    '"2026-12","","a,""b"";c\r\nd","EUR",-1234.56789\r\n' +
    '"2026-12","31","","EUR",0\r\n',
  );
});

it('neutralizes formula-like text in headers and each axis without changing numeric cells', () => {
  expect(toOlapCsv({
    rowFields: ['=1+1', ' \t+2'],
    columnFields: ['@SUM(1)'],
    pageFields: ['-1'],
    rows: [{
      rowHeaders: ['\ttext', '\ntext'],
      columnHeaders: ['\uFEFF\uFF1D2'],
      pageHeaders: ['-42'],
      value: -42,
    }],
  }, '\rAmount')).toBe(
    `\uFEFF"'=1+1","' \t+2","'@SUM(1)","'-1","'\rAmount"\r\n` +
    `"'\ttext","'\ntext","'\uFEFF\uFF1D2","'-42",-42\r\n`,
  );
});

it('writes headers even when there are no export rows', () => {
  expect(toOlapCsv({ rowFields: [], columnFields: [], pageFields: [], rows: [] }, 'Value'))
    .toBe('\uFEFF"Value"\r\n');
});

it('rejects a malformed measure instead of writing unchecked text into a numeric cell', () => {
  expect(() => toOlapCsv({
    rowFields: [], columnFields: [], pageFields: [],
    rows: [{ rowHeaders: [], columnHeaders: [], pageHeaders: [], value: '=1+1' as unknown as number }],
  }, 'Value')).toThrow(TypeError);
});
