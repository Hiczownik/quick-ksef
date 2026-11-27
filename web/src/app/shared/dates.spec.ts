import { addDays, daysBetween, todayInPoland } from './dates';

describe('todayInPoland', () => {
  it.each([
    { utc: '2026-11-25T22:59:00Z', today: '2026-11-25' }, // 23:59 in Warsaw (winter, UTC+1)
    { utc: '2026-11-25T23:30:00Z', today: '2026-11-26' }, // already 00:30 the next day in Warsaw
    { utc: '2026-07-01T22:30:00Z', today: '2026-07-02' }, // summer time, UTC+2
  ])('$utc is $today in Poland', ({ utc, today }) => {
    expect(todayInPoland(new Date(utc))).toBe(today);
  });
});

describe('addDays', () => {
  it.each([
    { date: '2026-11-26', days: '14', result: '2026-12-10' },
    { date: '2026-12-30', days: '3', result: '2027-01-02' },
    { date: '2028-02-28', days: '1', result: '2028-02-29' }, // leap year
    { date: '2026-03-28', days: '2', result: '2026-03-30' }, // across the change to summer time
  ])('$date + $days days = $result', ({ date, days, result }) => {
    expect(addDays(date, Number(days))).toBe(result);
  });
});

describe('daysBetween', () => {
  it.each([
    { from: '2026-11-24', to: '2026-11-27', result: '3' },
    { from: '2026-11-27', to: '2026-11-24', result: '-3' },
    { from: '2026-12-30', to: '2027-01-02', result: '3' },
    { from: '2026-03-28', to: '2026-03-30', result: '2' }, // across the change to summer time
  ])('$from → $to = $result days', ({ from, to, result }) => {
    expect(daysBetween(from, to)).toBe(Number(result));
  });
});
