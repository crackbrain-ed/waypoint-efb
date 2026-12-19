// Which vitals changed between two reads. A value that first appears, or that was or became "can't tell", is not a change.
import type { Vital } from './flightScreen.ts';

const CANT_TELL = "can't tell";
const watched = new Set(['qnh', 'runway', 'squawk']);

/** The words of a vital, or null while it is not known. */
export function known(vital: Vital | undefined): string | null {
  if (!vital || vital.state === 'unknown' || !vital.value || vital.value.length === 0) return null;
  const words = vital.value.map((part) => (part.unit ? `${part.text} ${part.unit}` : part.text)).join(' ').trim();
  return words === '' || words.toLowerCase() === CANT_TELL ? null : words;
}

/** The vitals whose known value differs from the last known one, with what they were. */
export function changes(prev: Vital[] | null, next: Vital[]): Map<string, { was: string }> {
  const out = new Map<string, { was: string }>();
  if (!prev) return out;
  for (const vital of next) {
    if (!watched.has(vital.key) && !vital.words) continue;
    const [was, now] = [known(prev.find((p) => p.key === vital.key)), known(vital)];
    if (was !== null && now !== null && was !== now) out.set(vital.key, { was });
  }
  return out;
}
