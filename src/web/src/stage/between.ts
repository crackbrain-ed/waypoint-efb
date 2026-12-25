// Between the two airports before a flight: how far it is, and about how long it takes. Over the globe until there is a plan, then the plan's own.
import type { Snapshot } from '../state.ts';
import { formatNumber } from '../wire/format.ts';
import { live } from '../wire/select.ts';
import type { Ends } from './light.ts';
import { isSpot, type Spot } from './sun.ts';

/** The core's own globe, in nautical miles. */
const RADIUS = 3440.065;
export function greatCircle(a: Spot, b: Spot): number {
  const rad = Math.PI / 180, h = Math.sin(((b.lat - a.lat) * rad) / 2) ** 2 + Math.cos(a.lat * rad) * Math.cos(b.lat * rad) * Math.sin(((b.lon - a.lon) * rad) / 2) ** 2;
  return 2 * RADIUS * Math.asin(Math.min(1, Math.sqrt(h)));
}

export interface Way { nm: string | null; time: string | null }
const hours = (minutes: number) => `about ${Math.floor(minutes / 60)}:${String(minutes % 60).padStart(2, '0')} h`;

/** `minutes`: how long the chosen flight is by the airline's list, where one is chosen. Without a destination there is nothing. */
export function betweenAirports(s: Snapshot, { from, to }: Ends, minutes: number | null = null): Way | null {
  const fixes = (live.planFixes(s) ?? []).flatMap(({ lat, lon }) => (lat !== null && lon !== null && isSpot({ lat, lon }) ? [{ lat, lon }] : []));
  const planned = fixes.length > 1 ? fixes.slice(1).reduce((sum, f, i) => sum + greatCircle(fixes[i], f), 0) : null, nm = planned ?? (from && to ? greatCircle(from, to) : null);
  const [off, on] = [live.planOffBlocks(s), live.planOnBlocks(s)].map((t) => (t ? Date.parse(t) : NaN)), long = on > off ? Math.round((on - off) / 60000) : minutes;
  if (nm === null && long === null) return null;
  return { nm: nm === null ? null : `${formatNumber(nm)} nm`, time: long === null || !(long > 0) ? null : hours(Math.round(long)) };
}
