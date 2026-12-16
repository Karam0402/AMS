import { describe, expect, it } from 'vitest';
import { filterItems } from './SearchSelect';

const items = [
  { code: 'IN-DL', label: 'New Delhi', hint: 'India' },
  { code: 'IN-MH-PNQ', label: 'Pune', hint: 'India / Maharashtra' },
  { code: 'US-NY', label: 'New York', hint: 'United States' },
];

describe('filterItems', () => {
  it('returns everything for an empty term', () => expect(filterItems(items, '  ')).toHaveLength(3));
  it('matches name, code or parent path, ignoring case', () => {
    expect(filterItems(items, 'delhi').map((i) => i.code)).toEqual(['IN-DL']);
    expect(filterItems(items, 'mh-pnq').map((i) => i.code)).toEqual(['IN-MH-PNQ']);
    expect(filterItems(items, 'maharashtra').map((i) => i.code)).toEqual(['IN-MH-PNQ']);
  });
  it('needs every word to match', () => expect(filterItems(items, 'new india').map((i) => i.code)).toEqual(['IN-DL']));
});
