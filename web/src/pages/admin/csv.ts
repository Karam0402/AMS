/** Parses CSV text (RFC 4180: quoted fields, doubled quotes, CRLF or LF). Returns rows of cells. */
export function parseCsv(text: string): string[][] {
  const rows: string[][] = [];
  let row: string[] = [];
  let cell = '';
  let quoted = false;
  const src = text.charCodeAt(0) === 0xfeff ? text.slice(1) : text;
  for (let i = 0; i < src.length; i++) {
    const ch = src[i]!;
    if (quoted) {
      if (ch === '"') {
        if (src[i + 1] === '"') { cell += '"'; i++; }
        else quoted = false;
      } else cell += ch;
    } else if (ch === '"') quoted = true;
    else if (ch === ',') { row.push(cell); cell = ''; }
    else if (ch === '\n' || ch === '\r') {
      if (ch === '\r' && src[i + 1] === '\n') i++;
      row.push(cell); rows.push(row); row = []; cell = '';
    } else cell += ch;
  }
  if (cell !== '' || row.length) { row.push(cell); rows.push(row); }
  return rows;
}

/** CSV import templates: header row plus example rows showing how parents work. */
export const IMPORT_TEMPLATES: Record<'locations' | 'departments', string[][]> = {
  locations: [
    ['Code', 'Name', 'ParentCode', 'LocationType', 'Address'],
    ['IN', 'India', '', 'Country', ''],
    ['IN-DL', 'Delhi', 'IN', 'State', ''],
    ['IN-DL-NDL', 'New Delhi', 'IN-DL', 'City', ''],
    ['IN-DL-NDL-HQ', 'Head office', 'IN-DL-NDL', 'Building', '12 Connaught Place, New Delhi 110001'],
    ['IN-DL-NDL-HQ-F1', 'First floor', 'IN-DL-NDL-HQ', 'Floor', ''],
  ],
  departments: [
    ['Code', 'Name', 'ParentCode'],
    ['OPS', 'Operations', ''],
    ['IT', 'Information technology', ''],
    ['IT-INFRA', 'IT infrastructure', 'IT'],
    ['IT-HELP', 'IT help desk', 'IT'],
  ],
};

/** Turns rows into CSV text (fields with comma, quote or line break are quoted). */
export function toCsvText(rows: string[][]): string {
  return rows.map((r) => r.map((v) => (/[",\r\n]/.test(v) ? `"${v.replace(/"/g, '""')}"` : v)).join(',')).join('\r\n') + '\r\n';
}

/** Saves CSV text as a file download (with a BOM so Excel reads UTF-8 names correctly). */
export function downloadCsv(fileName: string, text: string) {
  const url = URL.createObjectURL(new Blob(['\ufeff' + text], { type: 'text/csv;charset=utf-8' }));
  const a = document.createElement('a');
  a.href = url;
  a.download = fileName;
  document.body.appendChild(a);
  a.click();
  a.remove();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}
