import { describe, expect, it } from 'vitest';
import type { SlaClock } from '../../api/maintenance';
import { addWorkingMinutes } from './TicketSettingsPage';

const days = [1, 2, 3, 4, 5, 6, 7].map((day) => ({ day, isWorking: day <= 5, startTime: '09:00', endTime: '17:00' }));

describe('addWorkingMinutes', () => {
  it('counts every minute on the 24 x 7 clock', () => {
    const clock: SlaClock = { mode: '24x7', days, holidays: [] };
    expect(addWorkingMinutes(clock, new Date(2027, 0, 22, 16, 30), 480)).toEqual(new Date(2027, 0, 23, 0, 30));
  });

  it('skips nights, the weekend and holidays on working time', () => {
    const clock: SlaClock = { mode: 'Working', days, holidays: [{ date: '2027-01-25', name: 'Holiday' }] };
    expect(addWorkingMinutes(clock, new Date(2027, 0, 22, 16, 30), 60)).toEqual(new Date(2027, 0, 26, 9, 30));
    expect(addWorkingMinutes(clock, new Date(2027, 0, 22, 16, 30), 480)).toEqual(new Date(2027, 0, 26, 16, 30));
    expect(addWorkingMinutes(clock, new Date(2027, 0, 20, 21, 30), 60)).toEqual(new Date(2027, 0, 21, 10, 0));
  });
});
