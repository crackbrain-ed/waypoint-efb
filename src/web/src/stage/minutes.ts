// The gates that have only a clock: off blocks in whole minutes, from the snapshot's own time, and a gate at the end of a taxi as its time.
import { flightBand, offBlockMinutes, type TimeKind } from '../flightBand.ts';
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

const clock = (at: string) => formatTime(at).slice(0, -1);
/**
 * Off blocks of the open leg as a value; null without its time. After the plan's time it says that the aircraft is still there, and how long after.
 * It runs on the core's clock.
 */
export function untilOffBlocks(s: Snapshot, page: Page, more: (late: boolean) => StageList): StageValue | null {
  const { next } = flightBand(s, page.lost), wire = 'std.off';
  if (next?.id !== 'off' || !next.at) return null;
  // Nothing is counted down without the core; the plan's time still stands.
  if (next.when === null) return { wire, label: 'Off blocks', tag: { wire, text: 'plan', muted: false }, figure: clock(next.at), unit: 'Z', state: 'ok', more: more(false) };
  const { figure, late } = minutesLeft(next.at, live.now(s));
  return { wire, label: late ? 'Not off blocks yet' : 'Off blocks in', figure, unit: 'min', ...(late && { under: { wire, text: `after the plan, ${formatTime(next.at)}` } }), state: 'ok', more: more(late) };
}

/** An estimate with the plan's time under it where that is another one, or the plan's alone. */
export function timeOf(wire: string, label: string, { at, kind }: { at: string; kind: TimeKind | null }, plan: string | null | undefined, more: StageList): StageValue {
  const figure = clock(at), under = plan && clock(plan) !== figure ? { under: { wire, text: `plan ${clock(plan)}` } } : {};
  return { wire, label, ...(kind === 'plan' ? { figure, tag: { wire, text: 'plan', muted: false } } : { figure: `about ${figure}`, ...under }), unit: 'Z', state: 'ok', more };
}
/** On blocks after the landing: none once it has gone by, nor on an old reading of the sim. */
export function onBlocks(s: Snapshot, page: Page, more: StageList): StageValue | null {
  const { next } = flightBand(s, page.lost);
  if (next?.id !== 'on' || !next.at || next.when === null || Date.parse(next.at) <= Date.parse(live.now(s))) return null;
  return timeOf('txi.onb', 'On blocks', { at: next.at, kind: next.kind }, live.plan(s)?.times.onBlocks, more);
}
