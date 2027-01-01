// The airline's flights as the list shows them. Pure.
import type { FlightRow } from './state.ts';

export type Key = { to: string; callsign: string | null; departs: string | null };
export const sameRow = (a: Key | null | undefined, b: Key | null | undefined) =>
  !!a && !!b && a.to === b.to && a.callsign === b.callsign && a.departs === b.departs;

/** Today's first, by time; then those whose days can't be told; then the rest. */
export function ordered(flights: FlightRow[]): FlightRow[] {
  const rank = (f: FlightRow) => (f.today === true ? 0 : f.today === null ? 1 : 2);
  return [...flights].sort((a, b) => rank(a) - rank(b) || (a.departs ?? '~').localeCompare(b.departs ?? '~'));
}

const MINUTE = 60_000, DAY = 1440, WEEK = ['sun', 'mon', 'tue', 'wed', 'thu', 'fri', 'sat'];
const clockOf = (text: string | null) => { const m = /^(\d{1,2}):(\d\d)$/.exec(text?.trim() ?? ''); return m ? Number(m[1]) * 60 + Number(m[2]) : null; };
/** Whether the airline's own words for the days name this weekday. Days that can't be read name none. */
function flies(days: string | null, weekday: number): boolean {
  const words = (days ?? '').toLowerCase().split(/[^a-z]+/).filter(Boolean).map((w) => (w === 'daily' ? w : w.length < 3 ? '' : w.slice(0, 3)));
  return words.every((w) => w === 'daily' || WEEK.includes(w)) && (words.includes('daily') || words.includes(WEEK[weekday]));
}
/** Minutes the list's clock is ahead of UTC, as a row that flies today shows it. */
function aheadOf(row: FlightRow): number | null {
  const clock = clockOf(row.departs), at = row.scheduledAt ? Date.parse(row.scheduledAt) / MINUTE : NaN;
  if (clock === null || Number.isNaN(at)) return null;
  const ahead = (((clock - at) % DAY) + DAY) % DAY;
  return ahead > 840 ? ahead - DAY : ahead;
}
/**
 * The flights that left in the last hour or leave in the next, with the minutes until then, the nearest first.
 * `scheduledAt` is of the day the list was read, so the day before and the day after are looked at too.
 */
export function withinHour(flights: FlightRow[], now: string): Map<FlightRow, number> {
  const at = Date.parse(now) / MINUTE, list = flights.map(aheadOf).find((a) => a !== null) ?? null, found: [FlightRow, number][] = [];
  for (const row of flights) {
    const ahead = aheadOf(row) ?? list, clock = clockOf(row.departs);
    if (ahead === null || clock === null) continue;
    for (const by of [-1, 0, 1]) {
      const day = Math.floor((at + ahead) / DAY) + by, until = Math.round(day * DAY + clock - ahead - at);
      // 1 January 1970 was a Thursday.
      if (Math.abs(until) <= 60 && flies(row.days, (day + 4) % 7)) { found.push([row, until]); break; }
    }
  }
  return new Map(found.sort((a, b) => Math.abs(a[1]) - Math.abs(b[1])));
}

export function matching(flights: FlightRow[], text: string, placeOf: (code: string) => string[] = () => []): FlightRow[] {
  const wanted = fold(text);
  return wanted ? flights.filter((f) => [f.to, f.callsign, f.operator, ...f.types, ...placeOf(f.to)].some((v) => v && fold(v).includes(wanted))) : flights;
}

/** Lower case, without accents: "Éxample" is found by "example". */
export const fold = (s: string) => s.normalize('NFD').replace(/[\u0300-\u036f]/g, '').trim().toLowerCase();
