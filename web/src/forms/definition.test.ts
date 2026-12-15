import type { FormDefinition } from '../api/types';
import {
  addSection, cleanDefinition, codeFromLabel, conditionMet, fieldsOf, initialData, isVisible, missingRequired,
  moveField, newField, placeField, removeField, removeSection, toPayload, uniqueCode, updateField,
} from './definition';

const base = (): FormDefinition => ({
  sections: [{ code: 'General', title: 'General', columns: 2, sortOrder: 10 }],
  fields: [
    { code: 'SerialNo', label: 'Serial number', type: 'text', section: 'General', sortOrder: 10, required: true },
    { code: 'Status', label: 'Status', type: 'dropdown', section: 'General', sortOrder: 20, lookupList: 'LAPTOP_STATUS', defaultValue: 'IN_STOCK' },
    { code: 'AssignedTo', label: 'Assigned to', type: 'text', section: 'General', sortOrder: 30, requiredWhen: { field: 'Status', in: ['ASSIGNED'] }, visibleWhen: { field: 'Status', in: ['ASSIGNED', 'REPAIR'] } },
    { code: 'Cost', label: 'Cost', type: 'decimal', section: 'General', sortOrder: 40 },
  ],
});

describe('codes', () => {
  it('turns labels into field codes', () => {
    expect(codeFromLabel('Serial number')).toBe('SerialNumber');
    expect(codeFromLabel('2nd owner')).toBe('F2ndOwner');
    expect(codeFromLabel('Coût (₹)')).toBe('Cout');
  });

  it('adds a number when a code is taken, ignoring case', () => {
    expect(uniqueCode('Model', ['model'])).toBe('Model2');
    expect(uniqueCode('Model', ['Model', 'Model2'])).toBe('Model3');
  });
});

describe('layout editing', () => {
  it('places a new field before another one and renumbers', () => {
    const def = base();
    const f = newField(def, 'date', 'General');
    const next = placeField(def, f, 'General', 'Status');
    expect(fieldsOf(next, 'General').map((x) => x.code)).toEqual(['SerialNo', 'NewDate', 'Status', 'AssignedTo', 'Cost']);
    expect(fieldsOf(next, 'General').map((x) => x.sortOrder)).toEqual([10, 20, 30, 40, 50]);
  });

  it('moves a field into another section', () => {
    const { def, code } = addSection(base(), 'Purchase');
    const cost = def.fields.find((f) => f.code === 'Cost')!;
    const next = placeField(def, cost, code, null);
    expect(fieldsOf(next, 'Purchase').map((f) => f.code)).toEqual(['Cost']);
    expect(fieldsOf(next, 'General')).toHaveLength(3);
  });

  it('moves a field up within its section', () => {
    expect(fieldsOf(moveField(base(), 'Cost', -1), 'General').map((f) => f.code)).toEqual(['SerialNo', 'Status', 'Cost', 'AssignedTo']);
  });

  it('carries a renamed code into conditions', () => {
    const next = updateField(base(), 'Status', { code: 'State' });
    const assigned = next.fields.find((f) => f.code === 'AssignedTo')!;
    expect(assigned.visibleWhen?.field).toBe('State');
    expect(assigned.requiredWhen?.field).toBe('State');
  });

  it('clears conditions that pointed at a removed field', () => {
    const next = removeField(base(), 'Status');
    expect(next.fields.find((f) => f.code === 'AssignedTo')!.visibleWhen).toBeNull();
  });

  it('keeps a section that still has fields', () => {
    expect(removeSection(base(), 'General').sections).toHaveLength(1);
  });

  it('drops empty values when cleaning', () => {
    const def = updateField(base(), 'Cost', { rules: { min: 0, max: null, pattern: '' }, placeholder: '', unique: false });
    const cost = cleanDefinition(def).fields.find((f) => f.code === 'Cost')!;
    expect(cost.rules).toEqual({ min: 0 });
    expect('placeholder' in cost).toBe(false);
    expect('unique' in cost).toBe(false);
  });
});

describe('record entry', () => {
  it('matches conditions as text, ignoring case', () => {
    expect(conditionMet({ field: 'Status', in: ['assigned'] }, { Status: 'ASSIGNED' })).toBe(true);
    expect(conditionMet({ field: 'Status', in: ['assigned'] }, {})).toBe(false);
  });

  it('starts from defaults and follows conditions', () => {
    const def = base();
    const data = initialData(def);
    expect(data).toEqual({ Status: 'IN_STOCK' });
    const assigned = def.fields.find((f) => f.code === 'AssignedTo')!;
    expect(isVisible(assigned, data)).toBe(false);
    expect(isVisible(assigned, { Status: 'ASSIGNED' })).toBe(true);
  });

  it('reports required and conditionally required fields', () => {
    expect(missingRequired(base(), { Status: 'ASSIGNED' })).toEqual({
      SerialNo: 'Serial number is required.',
      AssignedTo: 'Assigned to is required.',
    });
  });

  it('sends numbers as numbers and leaves out hidden or empty values', () => {
    const payload = toPayload(base(), { SerialNo: 'SN-1', Status: 'IN_STOCK', AssignedTo: 'Asha', Cost: '1200.50' });
    expect(payload).toEqual({ SerialNo: 'SN-1', Status: 'IN_STOCK', Cost: 1200.5 });
  });
});
