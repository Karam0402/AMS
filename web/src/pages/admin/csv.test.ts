import { describe, expect, it } from 'vitest';
import { parseCsv } from './csv';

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
