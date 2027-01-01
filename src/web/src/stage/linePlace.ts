// The flight as one line, and what stands where on it: the gates with their times, the aircraft, the stretches, the height. A place on the
// line is a figure of its own, the same for every flight: off blocks 0, taxi out 1, take-off 2, on blocks 15.5, the stand it leaves before all of them. The words of a time are the page's.
import { flightBand, type Gate, type GateId, type TimeKind } from '../flightBand.ts';
import { endsOf } from '../flightPage.ts';
import { screenStage } from '../flightScreen.ts';
import { level as levelOf } from '../openLeg.ts';
import { delayText } from '../plan.ts';
import { outline } from '../planProfile.ts';
import type { Debrief, KeptPlace, Snapshot } from '../state.ts';
import { formatNumber } from '../wire/format.ts';
import { live } from '../wire/select.ts';
import { branchPlace, forksOf, rejections, taxiAfter, type Fork } from './fork.ts';
import { pointsAhead, runsUntil } from './more.ts';
import { unheard } from './sentence.ts';
import type { Page } from './values.ts';
import type { LineWind } from './wind.ts';

type Points = readonly (readonly [number, number])[];
/** Straight between the points of a list that rises; null outside of it. */
export function along(points: Points, at: number): number | null {
  const after = points.findIndex(([x]) => x >= at);
  if (after < 0) return null;
  const [x, y] = points[after];
  if (x === at) return y;
  if (after === 0) return null;
  const [fromX, fromY] = points[after - 1];
  return fromY + ((y - fromY) * (at - fromX)) / (x - fromX);
}

export const gateAt: Record<GateId, number> = { off: 0, to: 2, toc: 5.4, tod: 9.2, ld: 12.5, on: 15.5 };
export const TAXI_OUT = 1, TAXI_IN = 13.5;

/** The steps before the flight, as stops of the same line. */
export type StopId = 'book' | 'plan' | 'file' | 'start' | 'connect';
export interface LineNode {
  id: GateId | 'gateOut' | 'taxiOut' | 'taxiIn' | StopId | `rejected${number}` | `around${number}` | 'turn' | 'stand' | 'standBefore' | `left-${GateId}`; at: number; icon: string; label: string;
  /** Under the label: that the gate was passed or not seen, the taxiway, or beside its time the stand. */
  note: string | null;
  /** When, and whether that was seen, is an estimate or is the plan's. `passed`: that time of the plan has gone by, or the one of a gate before it. */
  time: { at: string; kind: 'seen' | 'estimate' | 'plan'; passed?: true } | null;
  state: 'done' | 'ahead' | 'at' | 'working' | 'turn' | 'failed' | 'skipped';
  /** Its plugin is off: the step is the pilot's. */
  yours?: true;
  /** Its words stand above the line. */
  above: boolean;
}
/** Where the aircraft stands before it moves: a whole aircraft before the first gate. The line comes from the stops of the evening before it. */
export const AT_STAND = -1, BEFORE = -2;
export type StretchKind = 'flown' | 'flownOffline' | 'aheadAtc' | 'aheadNoAtc' | 'aheadUnknown' | 'turbulence' | 'storms' | 'untold';
/** A later one is drawn over an earlier one. */
export interface LineStretch { from: number; to: number; kind: StretchKind; label: string | null }
/** What stands on the line beside its nodes: where a sector begins, a point of the plan, the sunset. A point without words is only a point. */
/** A sector has its station's frequency and kind, and is `likely` where that is worked out. */
export interface LineMark { at: number; kind: 'sector' | 'point' | 'light'; label: string; frequency?: string | null; station?: 'delivery' | 'ground' | 'tower' | 'approach' | 'control'; likely?: boolean }
/** Where the pilot has to be back. `soon`: they are called back now. */
export interface LineAway { at: number; label: string; soon: boolean }
export interface LineModel {
  nodes: LineNode[];
  /** Where the line begins: its first stop. */
  start: number;
  /** Place and height, 0 on the ground and 1 at the highest of the plan. Empty without a plan: a flat line. */
  heights: [number, number][];
  stretches: LineStretch[];
  marks: LineMark[];
  away: LineAway | null;
  /** The stop the stage is at, where it has one: it never goes without its words. */
  own: LineNode['id'] | null;
  /** The wind over it, at the aircraft and where the plan has one. */
  winds: LineWind[];
  /** `placed`: a reading of where it is put it there. Otherwise it is held, and dim: it is not said to be there now. */
  aircraft: { at: number; placed: boolean; pitch: number; type: string | null; gear: boolean; dim: boolean };
  /** The part of the line in the picture, and how much of the height the line takes. `part`: the leg the flight is on, to which the picture adds the room beside it, or all of a flight that is over. `needs`: a place beyond the next stop that the pilot has to see (leg.ts). */
  camera: { from: number; to: number; rise: number; part?: 'leg' | 'whole'; needs?: number };
  /** Where the flight left its line (fork.ts). The places of this model are the canonical ones until the picture is made. */
  fork?: Fork | null;
  /** Where the flight left the line in the air, and the heights it goes on with from there. */
  branches?: { at: number; heights: [number, number][] }[];
  /** What stays of the plan beside the branch: its own heights and stops, faint. */
  left?: { from: number; to: number; fades?: true; heights: [number, number][]; nodes: LineNode[] } | null;
}

export const drawn: Record<GateId, { icon: string; label: string; above: boolean }> = {
  off: { icon: 'off-blocks', label: 'Off blocks', above: false }, to: { icon: 'takeoff', label: 'Take-off', above: false },
  toc: { icon: 'stage-cruise', label: 'Top of climb', above: true }, tod: { icon: 'stage-descent', label: 'Top of descent', above: true },
  ld: { icon: 'landing', label: 'Landing', above: false }, on: { icon: 'on-blocks', label: 'On blocks', above: false },
};

/** When the descent was first seen to begin: after a go-around the flight climbs again, and that gate stays behind it. */
const descentAt = (s: Snapshot): string | null => live.stages(s)?.find((e) => e.id === 'descent')?.at ?? null;
const levelAt = (s: Snapshot): string | null => live.stages(s)?.find((e) => e.id === 'cruise')?.at ?? null;
type Ahead = { at: string; kind: 'estimate' | 'plan' };
/** The real time off blocks and the plan's time for the taxi, else the plan's take-off; null once both have gone by. `taxis`: only then is there an estimate. */
export function takeOffAhead(s: Snapshot, taxis = true): Ahead | null {
  const off = live.figures(s)?.offBlocksAt, { offBlocks, takeOff } = live.plan(s)?.times ?? {}, now = Date.parse(live.now(s));
  if (!takeOff) return null;
  const taxi = offBlocks ? Date.parse(takeOff) - Date.parse(offBlocks) : NaN, about = off ? Date.parse(off) + taxi : NaN;
  if (taxis && taxi >= 0 && about > now) return { at: new Date(about).toISOString(), kind: 'estimate' };
  return Date.parse(takeOff) > now ? { at: takeOff, kind: 'plan' } : null;
}

const plus = (at: string, ms: number) => new Date(Date.parse(at) + ms).toISOString();
/** So much later than the plan the flight goes before the take-off, in ms, by the rule of the core (PlanTimes.OnGround): as the aircraft left, at the gate as if it left now, and never off the ground before now. */
function lateBy(s: Snapshot): number {
  const { offBlocks, takeOff } = live.plan(s)?.times ?? {}, now = Date.parse(live.now(s)), planned = Date.parse(offBlocks ?? ''), left = Date.parse(live.figures(s)?.offBlocksAt ?? '');
  const late = (screenStage(s) === 'prepare' ? Math.max(0, now - planned) : left - planned) || 0;
  return Math.max(late, takeOff ? now - Date.parse(takeOff) : late);
}
/** Level for so long, in ms within so many feet, the flight had ended its climb. */
const HELD = 5 * 60000, LEVEL_FT = 300;
/** The top of climb that is told is the last step's: after a step climb it says nothing of how late the flight is. */
function stepped(s: Snapshot): boolean {
  const cruise = live.stages(s)?.find((e) => e.id === 'cruise'), top = Date.parse(cruise?.at ?? '');
  let from: { at: number; feet: number } | null = null;
  for (const p of live.profile(s) ?? []) {
    const at = Date.parse(p.at), feet = p.onGround === false ? p.pressureAltitudeFt ?? p.altitudeFt : null;
    if (!(at < top)) break;
    if (feet === null) from = null;
    else if (!from || Math.abs(feet - from.feet) > LEVEL_FT) from = { at, feet };
    else if (at - from.at >= HELD) return true;
  }
  return !!cruise?.repeat;
}
/** So much later or earlier than the plan the gates ahead come, in ms: in the air as the latest gate that was seen. Null: the plan's times stand. */
function delayOf(s: Snapshot): number | null {
  const stage = screenStage(s), f = live.figures(s), times = live.plan(s)?.times;
  if (stage === 'prepare') return lateBy(s) || null;
  if (stage === 'taxiOut') return f?.offBlocksAt && times?.offBlocks ? lateBy(s) : null;
  const seen = [[descentAt(s), times?.topOfDescent], [stepped(s) ? null : levelAt(s), times?.topOfClimb], [f?.takeOffAt, times?.takeOff], [f?.offBlocksAt, times?.offBlocks]].find(([at, plan]) => at && plan);
  return seen ? Date.parse(seen[0]!) - Date.parse(seen[1]!) : null;
}
/** The landing before the take-off: late or early the time the core asked the forecast for comes first. */
function landingAhead(s: Snapshot): Ahead | null {
  const plan = live.planLanding(s), late = lateBy(s);
  if (!plan) return null;
  return late || delayOf(s) !== null ? { at: live.weatherAtLanding(s)?.for ?? plus(plan, late), kind: 'estimate' } : { at: plan, kind: 'plan' };
}

const noTime = (g: Gate): Gate => ({ ...g, at: null, kind: null, note: '', difference: null });
/** A gate with a time that is still ahead, or without one. */
function withTime(s: Snapshot, g: Gate, next: Ahead | null): Gate {
  if (!next || Date.parse(next.at) <= Date.parse(live.now(s))) return noTime(g);
  return { ...g, ...next, note: '', difference: next.kind === 'estimate' ? g.plan && delayText(next.at, g.plan) : null };
}

/** Back at a stand after a rejected take-off the taxi is behind the aircraft all the same. */
const passedOf = (s: Snapshot, at: number): number => { const { length } = rejections(s).rejected; return at === AT_STAND && length ? taxiAfter(length) : at; };
/** The gates of the band. One that the band has ahead and the aircraft is past already is behind: seen, or passed. */
export function gatesOf(s: Snapshot, lost: boolean, at: number): Gate[] {
  const here = passedOf(s, at);
  const { stage, gates } = flightBand(s, lost), f = live.figures(s), delay = delayOf(s);
  const moved = (plan: string | null): Ahead | null => (delay === null || !plan ? null : { at: plus(plan, delay), kind: 'estimate' });
  return inOrder(gates.map((g) => {
    if (g.state === 'done' || g.state === 'missed') return g;
    if (g.id === 'to' && f?.offBlocksAt && here <= gateAt.to) return withTime(s, g, (stage === 'taxiOut' ? null : moved(g.plan)) ?? takeOffAhead(s, stage === 'taxiOut'));
    if (g.id === 'on' && g.at && g.kind === 'estimate' && stage === 'taxiIn') return withTime(s, g, { at: g.at, kind: g.kind });
    if (gateAt[g.id] >= here) {
      const next = g.id === 'off' || g.kind !== 'plan' ? null : g.id === 'ld' && (stage === 'prepare' || stage === 'taxiOut') ? landingAhead(s) : moved(g.plan);
      return next?.kind === 'estimate' ? withTime(s, g, next) : g;
    }
    const seen = g.id === 'off' ? f?.offBlocksAt : g.id === 'tod' ? descentAt(s) : g.id === 'toc' ? levelAt(s) : null;
    return seen ? { ...g, state: 'done', at: seen, kind: 'seen', note: '', difference: g.plan && delayText(seen, g.plan) } : { ...g, at: null, kind: null, note: 'passed', difference: null };
  }));
}
/** No time ahead is earlier than one before it: such a gate stands without its time. */
function inOrder(gates: Gate[]): Gate[] {
  let latest = -Infinity;
  return gates.map((g) => {
    if (!g.at) return g;
    const at = Date.parse(g.at);
    if (at < latest && g.state !== 'done') return noTime(g);
    latest = Math.max(latest, at);
    return g;
  });
}

/** A gate with the time the line has for it, for what stands elsewhere. */
export const gateOf = (s: Snapshot, id: GateId): Gate => gatesOf(s, false, gateAt.off).find((g) => g.id === id)!;

/** At the gate after the planned off blocks. */
const lateAtGate = (s: Snapshot): boolean => screenStage(s) === 'prepare' && Date.parse(live.planOffBlocks(s) ?? '') < Date.parse(live.now(s));
/** When it left or will leave. Null: now, or not known. */
export const leavesAt = (s: Snapshot): string | null => (lateAtGate(s) ? null : gateOf(s, 'off').at ?? live.planOffBlocks(s) ?? null);
/** When it will land. A silent sim tells none in the air. */
export function landsAt(s: Snapshot): { at: string; kind: TimeKind } | null {
  const stage = screenStage(s), about = live.landingAbout(s);
  if (stage !== 'prepare' && stage !== 'taxiOut') return about && !unheard(s) ? { at: about, kind: 'estimate' } : null;
  return landingAhead(s);
}

/** Where the aircraft is now, by the sim's own name. Null where none is read, and at another airport than the one of that end. */
function placeName(s: Snapshot, kind: 'stand' | 'taxiway', end: 'from' | 'to'): string | null {
  const place = live.airportPlace(s), airport = endsOf(s)[end];
  return place?.kind === kind && (!airport || place.airport === airport) ? place.name : null;
}
export const kept = (s: Snapshot, stage: KeptPlace['stage']) => live.keptPlaces(s)?.filter((p) => p.stage === stage).at(-1);
/** The stand it is on before the flight, then the one it left last, also while it is back at another one. Without a name of its own it is only parked. */
function firstStand(s: Snapshot): string {
  if (screenStage(s) === 'prepare' && !rejections(s).rejected.length) return placeName(s, 'stand', 'from') ?? 'Parked';
  const left = kept(s, 'taxiOut'), { from } = endsOf(s), airport = left?.airport ?? kept(s, 'climb')?.airport ?? (screenStage(s) === 'taxiOut' ? live.airportPlace(s)?.airport : null);
  return left && left.at === live.figures(s)?.offBlocksAt && (!from || airport === from) ? left.name : 'Parked';
}
/** The stand it came to at that time, where it is of the airport the page tells: the one it ended at, the one it is parked at while it stays open, else the planned one. */
function lastStand(s: Snapshot, at: string, d: Debrief | null): string | null {
  const stand = kept(s, 'onStand'), to = live.goingTo(s)?.booked ?? endsOf(s).to, stays = live.staysOpen(s);
  if (!stand || stand.at !== at) return null;
  const { airport, name } = stand;
  // Without its airport a stand is the planned one's only where the recording says that it ended as planned.
  if (!airport) return d && !d.ended ? name : null;
  return (d?.ended ? airport === d.ended.airport : stays ? airport !== to && stays.includes(airport) : !to || airport === to) ? name : null;
}

/** The stand, the gates and the two taxis; a taxi is done with the gate after it. `stands`: only then is it said to be at a stop. Without a plan nothing is ahead: only what is behind stands there. `d`: the debrief once it is read. */
export function nodesOf(s: Snapshot, lost: boolean, at: number, stands = true, d: Debrief | null = null): LineNode[] {
  const here = passedOf(s, at), gates = gatesOf(s, lost, here), planned = !!live.plan(s);
  let passed = false;
  const nodes = gates.map((g): LineNode => {
    // Past the top of descent in cruise the gate is still the next one of the band, and behind the aircraft.
    const behind = g.state === 'done' || g.state === 'missed' || g.note === 'passed';
    passed ||= !behind && !!g.plan && Date.parse(g.plan) < Date.parse(live.now(s));
    return {
      id: g.id, at: gateAt[g.id], ...drawn[g.id], note: behind && !g.at ? g.note : null, time: g.at && g.kind ? { at: g.at, kind: g.kind, ...(passed && g.kind === 'plan' && { passed }) } : null,
      state: behind ? 'done' : 'ahead',
    };
  });
  // Seen, and the aircraft still stands there.
  const stop = nodes.find((n) => (n.id === 'off' || n.id === 'ld' || (n.id === 'on' && n.time)) && n.at === here && n.state === 'done'), ground = live.ground(s);
  if (stop && stands) stop.state = 'at';
  const end = nodes.find((n) => n.id === 'on')!;
  if (end.time?.kind === 'seen') end.note = lastStand(s, end.time.at, d);
  const taxi = (at: number, until: GateId): LineNode['state'] => {
    const { state } = nodes.find((n) => n.id === until)!;
    return state === 'at' ? 'done' : state !== 'ahead' || here < at ? state : here > at ? 'done' : stands ? 'at' : state;
  };
  const left = !!live.figures(s)?.offBlocksAt, way = (part: 'taxiOut' | 'taxiIn', end: 'from' | 'to') => (!lost && ground?.part === part ? placeName(s, 'taxiway', end) : null);
  nodes.push(
    // Behind the aircraft only where it was seen to leave it: a flight joined in the air has none.
    ...(left || here <= AT_STAND ? [{ id: 'gateOut' as const, at: AT_STAND, icon: 'stand', label: firstStand(s), above: false, note: null, time: null, state: here > AT_STAND ? 'done' as const : here === AT_STAND && stands ? 'at' as const : 'ahead' as const }] : []),
    { id: 'taxiOut', at: TAXI_OUT, icon: 'stage-taxi-out', label: 'Taxi out', above: false, note: way('taxiOut', 'from'), time: null, state: taxi(TAXI_OUT, 'to') },
    { id: 'taxiIn', at: TAXI_IN, icon: 'stage-taxi-in', label: 'Taxi in', above: false, note: way('taxiIn', 'to'), time: null, state: taxi(TAXI_IN, 'on') },
  );
  // The band has the take-off ahead until the aircraft is in the air.
  if ((ground?.part === 'takeOffRoll' || ground?.part === 'linedUp' || (!ground && live.stage(s) === 'taxiOut')) && here === gateAt.to && stands) nodes.find((n) => n.id === 'to')!.state = 'at';
  return nodes.filter((n) => planned || n.state === 'done' || n.state === 'at').sort((a, b) => a.at - b.at);
}

/** `stands` false: the aircraft is drawn there, and there is none in the sim. */
export interface Place { at: number; placed: boolean; stands?: boolean }
/** The legs in the air: from where to where, whether the gate at the end is behind already, and the time to it from where the aircraft is. */
const legs = {
  climb: { from: 'to', to: 'toc', past: (s: Snapshot) => live.toTopOfClimb(s) == null && !!live.plan(s)?.times.topOfClimb, minutes: live.topOfClimbMinutes },
  cruise: { from: 'toc', to: 'tod', past: (s: Snapshot) => live.toTopOfDescent(s) == null && !!live.plan(s)?.times.topOfDescent, minutes: live.topOfDescentMinutes },
  descent: { from: 'tod', to: 'ld', past: () => false, minutes: live.toGoMinutes },
} as const satisfies Record<string, { from: GateId; to: GateId; past: (s: Snapshot) => boolean; minutes: (s: Snapshot) => number | null | undefined }>;

/**
 * Where the aircraft is in the air: by the time flown since the gate behind it and the time left to the one ahead, from where it is on the
 * route. Never by the plan's times: without its place it is held where it was last placed, or at the gate the leg began with.
 */
export function airPlace(s: Snapshot, page: Page, leg: keyof typeof legs): Place {
  const branch = branchPlace(s, lastOf(s, page));
  if (branch) return branch;
  const { from, to, past, minutes } = legs[leg], [a, b] = [gateAt[from], gateAt[to]];
  // After a go-around the flight climbs again with the top of descent behind it: it is where the descent would have it, by the same two times.
  const down = leg === 'descent' || live.toTopOfDescent(s) != null ? null : descentAt(s), left = live.toGoMinutes(s);
  if (down && left != null) {
    const flown = Math.max(0, Date.parse(live.simReadAt(s) ?? live.now(s)) - Date.parse(down)), whole = flown + left * 60000;
    return { at: gateAt.tod + (whole > 0 ? flown / whole : 1) * (gateAt.ld - gateAt.tod), placed: true };
  }
  // The gate is behind, and the stage after it has not begun.
  if (live.toGo(s) != null && past(s)) return { at: b, placed: true };
  const share = minutes(s) == null ? null : flightBand(s, page.lost).share;
  if (share !== null) return { at: a + share * (b - a), placed: true };
  const last = page.last?.flight === live.flightId(s) ? page.last : null;
  return { at: last ? Math.min(down ? gateAt.ld : b, Math.max(a, last.at)) : a, placed: false };
}

/** Where this page has placed the aircraft on this line of the flight. */
const lastOf = (s: Snapshot, page: Page): number | null => (page.last?.flight === live.flightId(s) && (page.last?.forks ?? 0) === forksOf(s) ? page.last!.at : null);

/** So long it stands at the taxi, in milliseconds, before it moves on; and at the end of its way it is so far while the next gate is not seen, so that it moves until then. */
const STANDS = 60000, MOST = 0.8;
/** The share of the way to the next gate, by the time since the taxi began and the plan's for it, less what the pushback or the roll-out took. 0 where one of them is not known. */
function taxied(s: Snapshot, left: string | null | undefined, from: string | null | undefined, to: string | null | undefined): number {
  const [began, gate, a, b] = [live.ground(s)?.since, left, from, to].map((t) => Date.parse(t ?? '')), whole = b - a - (began - gate);
  return whole >= STANDS ? MOST * Math.min(1, Math.max(0, (runsUntil(s) - began - STANDS) / whole)) : 0;
}

/**
 * On the ground: at the gate that was seen until the taxi is told, then at the taxi, and on from there by the way left to the runway, else by the clock. Never back, but from Take-off once the sim says that it taxis: a place this page has shown stays behind it. After a rejected take-off it goes on from there.
 * A silent sim tells no part and no rejection, so without such a place it stands at the taxi.
 */
export function taxiPlace(s: Snapshot, page: Page, leg: 'out' | 'in'): Place {
  // Parked elsewhere, whatever its movement is told to be.
  if (leg === 'in' && live.staysOpen(s)) return { at: gateAt.on, placed: true };
  const out = leg === 'out', again = out ? rejections(s).rejected.length : 0, [gate, taxi, next] = out ? [gateAt.off, taxiAfter(again), gateAt.to] : [gateAt.ld, TAXI_IN, gateAt.on], f = live.figures(s), part = live.ground(s)?.part;
  const was = lastOf(s, page), last = was !== null && was >= gate && was < next ? was : out && was === next ? (part ? taxi : next) : null;
  const waits = !again && (part === (out ? 'pushback' : 'rollOut') || (!part && !!(out ? f?.offBlocksAt : f?.landedAt) && !unheard(s)));
  const times = live.plan(s)?.times, way = out ? live.ground(s)?.way : undefined, share = way !== undefined ? MOST * way : out ? taxied(s, f?.offBlocksAt, times?.offBlocks, times?.takeOff) : taxied(s, f?.landedAt, times?.landing, times?.onBlocks);
  const at = out && (part === 'takeOffRoll' || part === 'linedUp') ? next : waits ? gate : part ? taxi + share * (next - taxi) : last ?? taxi;
  return { at: Math.max(at, last ?? at), placed: true };
}

/** The place on the line so many miles ahead of the aircraft; null where the route is not known. */
export function milesAhead(s: Snapshot, here: number): ((nm: number) => number) | null {
  const toGo = live.toGo(s);
  if (toGo == null || toGo <= 0) return null;
  const points: [number, number][] = [[0, here]];
  for (const [nm, at] of [[live.toTopOfClimb(s), gateAt.toc], [live.toTopOfDescent(s), gateAt.tod]] as const) if (nm != null && nm > points.at(-1)![0] && nm < toGo && here < at) points.push([nm, at]);
  points.push([toGo, gateAt.ld]);
  return (nm) => along(points, Math.min(toGo, Math.max(0, nm)))!;
}

/** The stretch the warning is for, with its word; nothing where the aircraft can't be placed. */
export function warningStretch(s: Snapshot, here: number): LineStretch[] {
  const w = live.warning(s), place = milesAhead(s, here);
  if (!w || !place) return [];
  const [from, to] = [place(w.fromNm), place(w.toNm)];
  return to > from ? [{ from, to, kind: w.kind, label: w.kind === 'storms' ? 'thunderstorms' : w.kind }] : [];
}

/**
 * The plan's next points on the line. In cruise three, and the next has its distance; on the way down two, each with the level the plan has
 * there. All of them stand in the list of the stage.
 */
export function pointsOf(s: Snapshot, here: number, down: boolean): LineMark[] {
  const place = milesAhead(s, here);
  if (!place) return [];
  const points = pointsAhead(s).filter((p) => p.distanceNm > 0 && p.distanceNm < live.toGo(s)! && (!down || p.altitudeFt !== null)).slice(0, down ? 2 : 3);
  return points.map((p, i) => ({ at: place(p.distanceNm), kind: 'point', label: down ? `${p.ident}, plan ${levelOf(p.altitudeFt)}` : i ? '' : `${p.ident}, ${formatNumber(p.distanceNm)} NM` }));
}

/** The plan's climb, cruise and descent, by place along the line. */
export function heightsOf(s: Snapshot): [number, number][] {
  const plan = live.plan(s);
  if (!plan) return [];
  const { times, fixes } = plan;
  const gates: [string | null, GateId][] = [[times.offBlocks, 'off'], [times.takeOff, 'to'], [times.topOfClimb, 'toc'], [times.topOfDescent, 'tod'], [times.landing, 'ld'], [times.onBlocks, 'on']];
  const byTime = gates.flatMap(([at, id]): [number, number][] => (at ? [[Date.parse(at), gateAt[id]]] : []));
  const points = outline(times, fixes, fixes.find((f) => f.altitudeFt !== null)?.altitudeFt ?? 0);
  const highest = Math.max(...points.map(([, h]) => h), 0);
  if (highest <= 0) return [];
  return points.flatMap(([time, height]): [number, number][] => {
    const at = along(byTime, time);
    return at === null ? [] : [[at, height / highest]];
  });
}
