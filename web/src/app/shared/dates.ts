/**
 * Dates on invoices are calendar days ("2026-11-26"), the same as DateOnly in the API.
 * They stay strings: a JavaScript Date is a moment in time, and converting it with toISOString()
 * turns 26 November 00:30 in Warsaw into "2026-11-25" (UTC). Native <input type="date"> uses this
 * format too, so no conversion is needed anywhere.
 */

const POLAND_TIME_ZONE = 'Europe/Warsaw';
const ISO_DATE_LENGTH = 'yyyy-MM-dd'.length;
const MONTH_OFFSET = 1;

// The en-CA locale formats dates as yyyy-MM-dd.
const isoDateInPoland = new Intl.DateTimeFormat('en-CA', {
  timeZone: POLAND_TIME_ZONE,
  year: 'numeric',
  month: '2-digit',
  day: '2-digit',
});

/** Today's date in Poland, whatever the time zone of the user's computer. */
export function todayInPoland(now: Date = new Date()): string {
  return isoDateInPoland.format(now);
}

/** Calendar arithmetic in UTC, where there are no daylight saving jumps: ("2026-12-30", 3) → "2027-01-02". */
export function addDays(isoDate: string, days: number): string {
  const [year = 0, month = 1, day = 1] = isoDate.split('-').map(Number);
  return new Date(Date.UTC(year, month - MONTH_OFFSET, day + days))
    .toISOString()
    .slice(0, ISO_DATE_LENGTH);
}

const HOURS_PER_DAY = 24;
const MINUTES_PER_HOUR = 60;
const SECONDS_PER_MINUTE = 60;
const MS_PER_SECOND = 1000;
const MS_PER_DAY = HOURS_PER_DAY * MINUTES_PER_HOUR * SECONDS_PER_MINUTE * MS_PER_SECOND;

function utcDay(isoDate: string): number {
  const [year = 0, month = 1, day = 1] = isoDate.split('-').map(Number);
  return Date.UTC(year, month - MONTH_OFFSET, day);
}

/** Whole calendar days from one date to another: ("2026-11-24", "2026-11-27") → 3; negative when `to` is earlier. */
export function daysBetween(from: string, to: string): number {
  return Math.round((utcDay(to) - utcDay(from)) / MS_PER_DAY);
}
