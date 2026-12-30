// The minutes of an invented flight and what is inside its parts, as the core answers them beside its recording.
import type { Debrief, FlightMoments, FlightPage, Insights, InsideParts, MeasureId, Moment, MomentPhase, ToldSide, WeatherSides } from '../state.ts';
import type { EveningSlipProps } from '../ui/data/EveningSlip.tsx';

/** What the pilot pressed on the top of a flight, one after the other. */
export interface Pressed { value?: MeasureId; part?: NonNullable<EveningSlipProps['value']>; }
export type Minutes = FlightMoments | 'reading' | { refused: string };

const PHASES: MomentPhase[] = [...(['waypoint', 'tool', 'services', 'pilot'] as const).map((step) => ({ stage: 'prepare' as const, step })), ...(['taxiOut', 'climb', 'cruise', 'descent', 'approach', 'taxiIn', 'onStand'] as const).map((stage) => ({ stage, step: null }))];
const station = (kind: 'tower' | 'approach' | 'centre', callsign: string, name: string | null) => ({ state: 'station' as const, kind, callsign, name });
const ATC: FlightMoments['atc'] = [{ state: 'notKept', kind: null, callsign: null, name: null }, station('tower', 'XEXB_TWR', 'Example Tower'), station('centre', 'XEXX_CTR', 'Example Centre'), { state: 'noneSeen', kind: null, callsign: null, name: null }, station('tower', 'XEXA_TWR', null)];

const came: ToldSide = { value: 1, reason: null };
/** A value for every whole minute from the Dispatch to the stand, and for each moment that has a name. `none`: nothing was recorded from the one minute to the other. `before`: from before ATC was kept, with the wind from behind. */
export function momentsOf(d: Debrief, none: [from: number, to: number] | null = null, { rough = { roughTold: came, roughMet: came }, before = false }: { rough?: Pick<WeatherSides, 'roughTold' | 'roughMet'>; before?: boolean } = {}): FlightMoments {
  const from = d.start!.at!, { offBlocksAt, takeOffAt, landedAt, onBlocksAt } = d.figures, minute = (at: string | null) => Math.round(((Date.parse(at!) - Date.parse(from)) / 60_000) * 10) / 10;
  const [off, up, down, on] = [offBlocksAt, takeOffAt, landedAt, onBlocksAt].map(minute), way = d.profile.points.map((p) => ({ at: minute(p.at), feet: p.altitudeFt })), descent = d.topOfDescentAt ? minute(d.topOfDescentAt) : null;
  const feetAt = (at: number) => { const next = way.findIndex((p) => p.at >= at), [a, b] = [way[next - 1], way[next]]; return !a || a.feet === null || b.feet === null ? b?.feet ?? null : a.feet + ((at - a.at) / (b.at - a.at || 1)) * (b.feet - a.feet); };
  const named = new Map([[off, 'offBlocks'], [up, 'takeOff'], [down, 'touchdown'], [on, 'onStand']] as const), minutes = new Set([...Array.from({ length: Math.floor(on) + 1 }, (_, at) => at), ...named.keys()]);
  const rows = [...minutes].sort((a, b) => a - b).map((at): Moment => {
    const air = at >= up && at < down, phase = at < 9 ? 0 : at < 15 ? 1 : at < off - 8 ? 2 : at < off ? 3 : at < up ? 4 : at < up + 24 ? 5 : at < (descent ?? down - 20) ? 6 : at < down - 7 ? 7 : at < down ? 8 : at < on ? 9 : 10;
    // Weaker near the ground, and in the middle of the cruise.
    const high = air ? Math.min(1, feetAt(at)! / 36000) : 0, along = Math.round(8 + high * (5 + 3 * Math.cos(((at - up) / (down - up)) * 2 * Math.PI))), across = Math.round(high * 7 + (1 - high) * (at > (up + down) / 2 ? -9 : 3));
    const atc = at < off || before ? 0 : at < up + 8 ? 1 : at < up + 70 ? 2 : at < down - 5 ? 3 : 4, empty = { minute: at, phase, height: null, ground: null, speed: null, wind: null, along: null, across: null, plan: null, atc, ...(named.has(at) && { name: named.get(at) }) };
    if (none && at >= none[0] && at < none[1]) return empty;
    return { ...empty, height: air ? Math.round(feetAt(at)! / 10) * 10 : 500, ground: !air, speed: air ? Math.min(430, 140 + Math.round(Math.min(at - up, down - at) * 14)) : at >= off && at < on ? 14 : 0, wind: air ? Math.round(Math.hypot(along, across)) : 6, along: air ? (before ? along : -along) : null, across: air ? across : null, plan: air ? (before ? 18 : -18) : null };
  });
  const air = down - up, stretch = (from: number, to: number) => ({ from: Math.round((up + air * from) * 10) / 10, to: Math.round((up + air * to) * 10) / 10 }), { roughTold: told, roughMet: met } = rough;
  return { id: d.id, from, to: onBlocksAt!, every: 1, rows, phases: PHASES, atc: ATC, marks: { offBlocks: off, takeOff: up, descent, gate: null, touchdown: down, onBlocks: on }, touchdown: { wind: 12, along: before ? 8 : -8, across: -9, reason: null }, rough: { stretch: told.value ? stretch(0.42, 0.55) : null, told, came: met, met: met.value ? [{ ...stretch(0.43, 0.53), peakG: 1.4, told }] : [] }, reason: null };
}

/** `evenings` and `taxis`: so many before this one. */
export function insideFor(evenings = 20, taxis = 14, more: Partial<InsideParts> = {}): InsideParts {
  const from8 = <T,>(count: number, value: T) => (count < 8 ? null : value), taxi = (end: 'from' | 'to', airport: string, plan: number, middle: number, longest: number) => ({ airport, plan, middle: { value: from8(taxis, middle), count: taxis, of: taxis, toGo: 0 }, longest: taxis < 2 ? null : longest, sets: taxis ? { 'middle.of': `before=1768025040000;${end}=${airport}` } : null });
  return {
    steps: ([['waypoint', 8], ['tool', 7], ['services', 14], ['pilot', 6], ['unknown', 8]] as const).map(([id, middle]) => ({ id, middle: from8(evenings, middle), of: evenings })), toGo: 0,
    taxiOut: taxi('from', 'XEXB', 12, 13, 21), taxiIn: taxi('to', 'XEXA', 5, 6, 9), level: { value: 2, reason: null }, ...more,
  };
}

/** The rows of the logbook with the values the last flight is held against, so that its last 20 are flights of the book. */
export function agreed(view: Insights): Insights {
  const { usual } = view.last!, oldest = view.logbook.at(-1)!;
  if (view.logbook.length === 20) view.logbook.push({ ...oldest, id: 'f-first', date: '2025-06-01' });
  view.logbook.slice(1, 21).forEach((row, i) => { row.measures = view.measures.map((id) => usual.measures.find((m) => m.id === id)!.before.at(-1 - i) ?? null); row.aircraft = view.logbook[0].aircraft; });
  view.logbook[0].measures = view.measures.map((id) => usual.measures.find((m) => m.id === id)!.value);
  return view;
}
export const minutesOf = (view: Insights): Minutes => (view.home.latest?.figures.onBlocksAt && view.home.latest.start?.at ? momentsOf(view.home.latest) : 'reading');
const answer = <T extends object>(given: T | 'reading' | { refused: string }): Promise<T> => (given === 'reading' ? new Promise(() => {}) : 'refused' in given ? Promise.reject(new Error((given as { refused: string }).refused)) : Promise.resolve(structuredClone(given as T)));
/** The two calls of the top of a flight to the core. */
export const topCalls = (minutes: Minutes, page?: FlightPage | { refused: string }) => ({ moments: () => answer(minutes), ...(page && { flightPage: () => answer(page) }) });
