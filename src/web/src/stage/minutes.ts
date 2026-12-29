// The time left to a gate that has only a clock: off blocks and on blocks. In whole minutes, from the snapshot's own time.
import { flightBand, offBlockMinutes } from '../flightBand.ts';
import type { Snapshot } from '../state.ts';
import { durationParts, formatTime } from '../wire/format.ts';
import { live } from '../wire/select.ts';
import type { StageList } from './more.ts';
import type { Page, StageValue } from './values.ts';

const MINUTE = 60000;
/** So many minutes left, or late: "12", "1 h 05", and "under 1" in the last one. The unit is always minutes. */
export function minutesLeft(at: string, now: string): { figure: string; late: boolean } {
  const left = Date.parse(at) - Date.parse(now), late = left <= -offBlockMinutes.late * MINUTE;
  if (Math.abs(left) < MINUTE) return { figure: 'under 1', late };
  return { figure: durationParts(Math.abs(left)).map((p) => (p.unit === 'h' ? `${p.text} h` : p.text)).join(' '), late };
}

const labels = { off: ['Off blocks in', 'Off blocks'], on: ['On blocks in', 'On blocks'] } as const;
/**
 * The gate of the open leg as a value; null without its time. Off blocks that is late says so and warns; on blocks is an
 * estimate, and there is none once it has gone by. At the stand it runs on the core's clock; once the aircraft moves it rests on the sim's last reading, and an old one counts nothing down.
 */
export function untilGate(s: Snapshot, page: Page, id: 'off' | 'on', wire: string, more: StageList): StageValue | null {
  const { next } = flightBand(s, page.lost);
  if (next?.id !== id || !next.at) return null;
  if (id === 'on' && Date.parse(next.at) <= Date.parse(live.now(s))) return null;
  // Nothing is counted down without the core; at the stand the plan's time still stands.
  if (next.when === null) return id === 'off' ? { wire, label: 'Off blocks', tag: { wire, text: 'plan', muted: false }, figure: formatTime(next.at).slice(0, -1), unit: 'Z', state: 'ok', more } : null;
  const { figure, late } = minutesLeft(next.at, live.now(s));
  return { wire, label: labels[id][late ? 1 : 0], ...(late && { tag: { wire, text: 'late', muted: false, tone: 'caution' as const } }), figure, unit: 'min', state: 'ok', more };
}
