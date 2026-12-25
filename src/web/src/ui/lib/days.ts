// The days of a calendar, a column for each week from Monday to Sunday. Dates are plain days, as "2026-01-09"; no DOM.

const DAY = 86_400_000;
const at = (date: string) => Date.parse(`${date}T00:00:00Z`);
/** 0 is Monday. */
const weekday = (time: number) => (new Date(time).getUTCDay() + 6) % 7;

export interface DayAt { date: string; week: number; day: number }
/** Every day from the first to the last, with its place. */
export function daysOf(from: string, to: string): DayAt[] {
  const first = at(from), lead = weekday(first);
  return Array.from({ length: Math.max(0, Math.round((at(to) - first) / DAY) + 1) }, (_, i) => ({ date: new Date(first + i * DAY).toISOString().slice(0, 10), week: Math.floor((lead + i) / 7), day: (lead + i) % 7 }));
}
/** How many weeks a stretch of days touches. */
export const weeksOf = (from: string, to: string) => (daysOf(from, to).at(-1)?.week ?? 0) + 1;
/** The Monday so many weeks back, that of the last day counted as one; never before the first day. */
export function lastWeeks(from: string, to: string, weeks: number): string {
  const monday = at(to) - (weekday(at(to)) + (weeks - 1) * 7) * DAY;
  return monday > at(from) ? new Date(monday).toISOString().slice(0, 10) : from;
}
