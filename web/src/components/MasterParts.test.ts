import { describe, expect, it } from 'vitest';
import { dayWindow, filterByText, lastMonth, nextSort, sortRows, treeOrder, withAncestors } from './MasterParts';

describe('treeOrder', () => {
  it('puts children right after their parent with their level', () => {
    const out = treeOrder([
      { code: 'B', parentCode: null }, { code: 'A2', parentCode: 'A' }, { code: 'A', parentCode: null }, { code: 'A2X', parentCode: 'A2' },
    ]);
    expect(out.map((i) => `${i.code}:${i.level}`)).toEqual(['B:1', 'A:1', 'A2:2', 'A2X:3']);
  });
  it('treats an item whose parent is not in the list as top level', () => {
    expect(treeOrder([{ code: 'X', parentCode: 'GONE' }]).map((i) => i.level)).toEqual([1]);
  });
});

describe('grid sorting', () => {
  it('cycles ascending, descending, default', () => {
    const a = nextSort(null, 'name');
    expect(a).toEqual({ by: 'name', desc: false });
    const b = nextSort(a, 'name');
    expect(b).toEqual({ by: 'name', desc: true });
    expect(nextSort(b, 'name')).toBeNull();
    expect(nextSort(b, 'code')).toEqual({ by: 'code', desc: false });
  });

  it('sorts text naturally, keeps empty values last, and leaves the default order alone', () => {
    const rows = [{ c: 'A10' }, { c: '' }, { c: 'a2' }, { c: 'B1' }];
    const v = (r: { c: string }) => r.c;
    expect(sortRows(rows, { by: 'c', desc: false }, v).map(v)).toEqual(['a2', 'A10', 'B1', '']);
    expect(sortRows(rows, { by: 'c', desc: true }, v).map(v)).toEqual(['B1', 'A10', 'a2', '']);
    expect(sortRows(rows, null, v)).toBe(rows);
  });
});

describe('history window', () => {
  it('defaults to the last month up to today', () => {
    expect(lastMonth(new Date(2026, 11, 17))).toEqual({ from: '2026-11-17', to: '2026-12-17' });
  });

  it('includes the whole end day', () => {
    const w = dayWindow('2026-12-01', '2026-12-17');
    expect(new Date(w.to).getTime() - new Date(w.from).getTime()).toBe(17 * 86_400_000);
  });
});

describe('master search', () => {
  const items = [
    { code: 'IT', name: 'IT equipment', parentCode: null },
    { code: 'LAP', name: 'Laptops', parentCode: 'IT' },
    { code: 'GAME', name: 'Gaming laptops', parentCode: 'LAP' },
    { code: 'FUR', name: 'Furniture', parentCode: null },
  ];
  it('matches code or name anywhere, any case', () => {
    expect(filterByText(items, 'laptop').map((i) => i.code)).toEqual(['LAP', 'GAME']);
    expect(filterByText(items, 'fur').map((i) => i.code)).toEqual(['FUR']);
    expect(filterByText(items, '  ')).toBe(items);
  });
  it('keeps the parents of a match so the tree still makes sense', () => {
    expect([...withAncestors(items, filterByText(items, 'gaming'))].sort()).toEqual(['GAME', 'IT', 'LAP']);
  });
});
