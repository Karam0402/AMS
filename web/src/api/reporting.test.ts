import { formatCell, isNumeric, monthLabel, resolveDate } from './reporting';

const ymd = (d: Date) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;

describe('report helpers', () => {
  it('resolves relative date defaults like the server', () => {
    const today = new Date();
    expect(resolveDate('today')).toBe(ymd(today));
    const d = new Date(); d.setDate(d.getDate() - 30);
    expect(resolveDate('-30d')).toBe(ymd(d));
    const m = new Date(); m.setMonth(m.getMonth() - 3);
    expect(resolveDate('-3m')).toBe(ymd(m));
    expect(resolveDate('2026-01-31')).toBe('2026-01-31');
    expect(resolveDate(null)).toBe('');
  });

  it('formats cells by column kind', () => {
    expect(formatCell(null, 'Money')).toBe('');
    expect(formatCell('2026-03-04T10:20:30', 'Date')).toBe('2026-03-04');
    expect(formatCell('2026-03-04T10:20:30', 'DateTime')).toBe('2026-03-04 10:20');
    expect(formatCell(true, 'Bool')).toBe('Yes');
    expect(formatCell(0, 'Bool')).toBe('No');
    expect(formatCell(1234.5, 'Money')).toMatch(/1.?234.50/);
    expect(formatCell(97.25, 'Percent')).toMatch(/97.3%|97,3%/);
  });

  it('knows which kinds are numeric and labels months', () => {
    expect(isNumeric('Money')).toBe(true);
    expect(isNumeric('Text')).toBe(false);
    expect(monthLabel('bad')).toBe('bad');
    expect(monthLabel('2026-03')).toMatch(/Mar/);
  });
});
