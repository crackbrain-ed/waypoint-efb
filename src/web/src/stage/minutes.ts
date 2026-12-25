// The time left to a gate that has only a clock: off blocks, the take-off, on blocks. In whole minutes, from the snapshot's own time.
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

const labels = { off: ['Off blocks in', 'Off blocks'], to: ['Take-off in', 'Take-off'], on: ['On blocks in', 'On blocks'] } as const;
/**
 * The gate of the open leg as a value; null without its time. One that is late says so in words, and off blocks warns with it, as on the
 * page of today. At the stand it runs on the core's clock; once the aircraft moves it rests on the sim's last reading, and an old one counts nothing down.
 */
export function untilGate(s: Snapshot, page: Page, id: 'off' | 'to' | 'on', wire: string, more: StageList): StageValue | null {
  const { next } = flightBand(s, page.lost);
  if (next?.id !== id || !next.at) return null;
  // Nothing is counted down without the core; at the stand the plan's time still stands.
  if (next.when === null) return id === 'off' ? { wire, label: 'Off blocks', tag: { wire, text: 'plan', muted: false }, figure: formatTime(next.at).slice(0, -1), unit: 'Z', state: 'ok', more } : null;
  const { figure, late } = minutesLeft(next.at, live.now(s));
  return { wire, label: labels[id][late ? 1 : 0], ...(late && { tag: { wire, text: 'late', muted: false, ...(id === 'off' && { tone: 'caution' as const }) } }), figure, unit: 'min', state: 'ok', more };
}
