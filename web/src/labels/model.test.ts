import { describe, expect, it } from 'vitest';
import { fieldsFor, fitSheet, paginate, parseDesign, parseLayout, resolveText, starterDesign, toMm } from './model';

describe('label model', () => {
  it('fills {field} placeholders and leaves unknown ones empty', () => {
    expect(resolveText('Tag: {assetTag} / {nope}', { assetTag: 'LAP-1' })).toBe('Tag: LAP-1 / ');
    expect(resolveText(undefined, {})).toBe('');
  });

  it('converts inches to millimetres', () => {
    expect(toMm(2, 'in')).toBeCloseTo(50.8);
    expect(toMm(50, 'mm')).toBe(50);
  });

  it('lays labels out one per page on a roll and in a grid on a sheet, from a start position', () => {
    expect(paginate([1, 2, 3], { mode: 'roll' })).toEqual([[1], [2], [3]]);
    const sheet = { mode: 'sheet' as const, columns: 2, rows: 2, marginTop: 0, marginLeft: 0, gapX: 0, gapY: 0 };
    expect(paginate([1, 2, 3], sheet, 3)).toEqual([[null, null, 1, 2], [3]]);
  });

  it('fits as many labels as an A4 sheet takes', () => {
    const l = fitSheet(50, 25);
    expect(l.columns).toBe(3);
    expect(l.rows).toBe(10);
  });

  it('reads damaged JSON as an empty design and a roll layout', () => {
    expect(parseDesign('not json').elements).toEqual([]);
    expect(parseLayout('{"mode":"sheet","columns":3,"rows":0}')).toMatchObject({ mode: 'sheet', columns: 3, rows: 1 });
    expect(parseLayout(null)).toEqual({ mode: 'roll' });
  });

  it('starts a QR design with the page link and the first field, inside the label', () => {
    const d = starterDesign('qr', 'Asset', 50, 25);
    expect(d.elements.find((e) => e.type === 'qr')?.text).toBe('{url}');
    expect(d.elements.some((e) => e.text === '{assetTag}')).toBe(true);
    for (const e of d.elements) expect(e.x + e.w).toBeLessThanOrEqual(50.01);
  });

  it('offers a form\'s own fields with the record number first', () => {
    const f = fieldsFor('Form', [{ code: 'SERIAL', label: 'Serial', type: 'text', sortOrder: 1 }]);
    expect(f.map((x) => x.key).slice(0, 2)).toEqual(['recordNo', 'SERIAL']);
  });
});
