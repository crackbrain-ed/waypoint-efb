// How old a reading is, in words. What is old says so, always: with its age, with the time it was read, or in words where neither is known.
import { durationText, formatAge, formatTime } from '../wire/format.ts';

/** The time of an old reading and the snapshot's own. While the page has no connection the snapshot's time stands, so an age would stand with it: then the time it was read is said. */
export function oldText(at: string | null, now: string, lost: boolean): string {
  const ms = at === null ? NaN : Date.parse(now) - Date.parse(at);
  if (at === null || Number.isNaN(ms)) return 'old reading';
  if (lost) return `read ${formatTime(at)}`;
  return ms < 60000 ? 'under 1 min old' : `${durationText(ms)} old`;
}

/** How long ago: "2 min". */
export const sinceText = (at: string, now: string): string => { const ms = Date.parse(now) - Date.parse(at); return ms < 60000 ? 'under 1 min' : durationText(ms); };

/** An old reading in a list. It says so where nobody knows the time too. */
export const lastRead = (at: string | null, now: string): string => readText(at, now, true) ?? 'old reading';

/** The same in a list: when it was read last, or how long ago while it is fresh. Null where that is not known. */
export function readText(at: string | null, now: string, stale: boolean): string | null {
  if (at === null || Number.isNaN(Date.parse(at))) return null;
  return stale ? `last read ${formatTime(at)}` : formatAge(at, now);
}
