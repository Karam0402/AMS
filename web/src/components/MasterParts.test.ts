import { describe, expect, it } from 'vitest';
import { treeOrder } from './MasterParts';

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
