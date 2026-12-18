import { describe, expect, it } from 'vitest';
import { IMPORT_TEMPLATES, parseCsv, toCsvText } from './csv';

describe('parseCsv', () => {
  it('reads quoted cells, doubled quotes, CRLF and a BOM', () => {
    expect(parseCsv('﻿Code,Name\r\nDEL,"New Delhi, NCR"\r\nX,"say ""hi"""\n')).toEqual([
      ['Code', 'Name'],
      ['DEL', 'New Delhi, NCR'],
      ['X', 'say "hi"'],
    ]);
  });

  it('keeps line breaks inside quotes and a last row without a newline', () => {
    expect(parseCsv('a,"line1\nline2"\nb,c')).toEqual([['a', 'line1\nline2'], ['b', 'c']]);
  });
});



describe('import templates', () => {
  it('round-trip through the parser, quoting the address with a comma', () => {
    for (const rows of Object.values(IMPORT_TEMPLATES)) expect(parseCsv(toCsvText(rows))).toEqual(rows);
    expect(toCsvText(IMPORT_TEMPLATES.locations)).toContain('"12 Connaught Place, New Delhi 110001"');
  });
  it('every parent appears earlier in the file', () => {
    for (const rows of Object.values(IMPORT_TEMPLATES)) {
      const seen = new Set<string>();
      for (const r of rows.slice(1)) { if (r[2]) expect(seen.has(r[2])).toBe(true); seen.add(r[0]!); }
    }
  });
});
