// What a value was before it changed: said beside the new one for a moment, so that a runway, a code or a pressure that is another one now is
// not missed. Only what the pilot acts on, and what is said in words. One that comes, or that was or is not known, has not changed.
import { flapsText } from '../openLeg.ts';
import type { Snapshot, Value } from '../state.ts';
import { verticalSpeedText } from '../wire/format.ts';
import { live } from '../wire/select.ts';
import type { AirportView } from './foot.ts';
import type { StageDrawing } from './model.ts';
import type { StageList } from './more.ts';
import { inUse, reportAt } from './runway.ts';

/** How long it is said, in milliseconds: as on the page before. */
export const WAS_MS = 2600;
/** The changes that are told now: what each value was, by its id. */
export type Was = ReadonlyMap<string, string>;
/** `of`: whose value it is; that of another flight or airport is no change. `words`: it is told as it changes to this. */
interface Known { of: string; text: string; words: boolean }

/** The values that are watched, as they are known now. An old reading is none: what it was before the sim went away is no news on its return. */
export function watched(s: Snapshot): Map<string, Known> {
  const out = new Map<string, Known>(), flight = live.flightId(s) ?? '', read = (v: Value | undefined) => (v?.state === 'ok' ? v.value : undefined);
  const add = (id: string, text: string | null | undefined, whose: unknown = '', words = true) => { if (text) out.set(id, { of: `${flight} ${whose}`, text, words }); };
  for (const end of ['from', 'to'] as const) {
    const place = end === 'from' ? live.from(s)?.value : live.goingTo(s)?.airport ?? live.to(s)?.value;
    const { runway, from } = inUse(s, end);
    // The plan's stands beside the one that is used.
    if (from !== 'used') add(`${end}.runway`, runway, place);
    add(`${end}.qnh`, reportAt(s, end)?.qnhHpa?.toString(), place);
  }
  add('squawk', live.online(s) === 'unknown' ? null : live.squawk(s));
  add('flaps', flapsText(read(live.flaps(s)), read(live.flapName(s)), read(live.flapPositions(s))));
  const on = read(live.autopilot(s)), vs = read(live.verticalSpeed(s)), rate = typeof vs === 'number' && Number.isFinite(vs) ? verticalSpeedText(vs) : null;
  if (typeof on === 'boolean') add('autopilot', on ? 'On' : 'Off');
  if (rate) add('rate', rate.word === 'Level' ? 'level' : `${rate.text} ${rate.unit}`, '', rate.word === 'Level');
  return out;
}

/** What changed from one known value to another, and what it was. */
export function changes(prev: ReadonlyMap<string, Known> | null, next: ReadonlyMap<string, Known>): Was {
  return new Map([...next].flatMap(([id, now]) => { const was = prev?.get(id); return was && now.words && was.of === now.of && was.text !== now.text ? [[id, `was ${was.text}`] as const] : []; }));
}

/** Where each of them stands on the page and in its lists. */
const at: Record<string, string> = { 'std.rwy': 'from.runway', 'air.run': 'to.runway', 'txo.squawk': 'squawk', 'air.flaps': 'flaps', 'air.autopilot': 'autopilot', 'air.vs': 'rate' };
const cellAt: Record<string, string> = { 'foot.rwy': 'runway', 'foot.qnh': 'qnh' };

const listed = (list: StageList, was: Was): StageList => ({ ...list, rows: list.rows.map((r) => { const told = was.get(at[r.wire]); return told ? { ...r, was: told } : r; }) });
/** The drawing of a stage with what is told now. The same one while nothing is. */
export function withWas<D extends StageDrawing>(drawing: D, was: Was): D {
  if (was.size === 0) return drawing;
  const { values, stops } = drawing;
  return {
    ...drawing, stops: Object.fromEntries(Object.entries(stops).map(([id, list]) => [id, listed(list, was)])),
    values: values.map((v) => { const told = was.get(at[v.wire]); return { ...v, more: listed(v.more, was), ...(told && { was: told }) }; }),
  };
}
/** The cells of an airport of the foot, in the same way. */
export const cellsWithWas = ({ end, cells }: Pick<AirportView, 'end' | 'cells'>, was: Was): AirportView['cells'] =>
  (was.size === 0 ? cells : cells.map((c) => { const told = c.wire && was.get(`${end}.${cellAt[c.wire]}`); return told ? { ...c, was: told } : c; }));
