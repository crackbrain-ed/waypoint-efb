// Where a flight leaves its line. Every stage works with the canonical places of linePlace.ts; here they become the places that are drawn, so that the aircraft always goes on to the right.
import type { GateId } from '../flightBand.ts';
import type { Ended, GoingTo, Snapshot } from '../state.ts';
import { live } from '../wire/select.ts';
import { greatCircle } from './between.ts';
import { planned } from './going.ts';
import { along, AT_STAND, BEFORE, drawn, gateAt, heightsOf, kept, TAXI_OUT, type LineModel, type LineNode, type LineStretch, type Place } from './linePlace.ts';
import type { Page } from './values.ts';

type Heights = [number, number][];
/** A fork in the air. `at`: its canonical place. `time`: when it was. */
export interface Leaves {
  kind: 'around' | 'back' | 'elsewhere'; at: number; time: string | null;
  /** Where it goes, and what was booked. */
  to?: string; booked?: string;
  /** Nobody said it: only the landing tells it, and not when. */
  unsaid?: true;
}

export interface Fork {
  /** So far to the right the line begins, after what the flight did before it came back to a stand. */
  base: number;
  /** When each take-off was rejected since the aircraft left its stand. */
  rejected: string[];
  /** For a flight that is over: what it did before it left its last stand, on the same line. */
  before?: { rejected: string[]; stand: string };
  /** The stand it came back to after that, by its name. */
  stand: string | null;
  /** What it left in the air, in the order it did. */
  air: Leaves[];
  /** The heights of the booked plan, by its canonical places. */
  plan: Heights;
  /** The heights of the line are those that were recorded, not the plan's. */
  recorded?: boolean;
  /** The aircraft was drawn here with the reading before, and does not go back behind it. Only the page has it: while the flight does not head for the booked airport no place is told, so the core can't tell where it stood. */
  least?: number;
}

/** So far after a fork on the ground the next take-off is, the stand it comes back to, and what is drawn while nobody knows which. */
const AGAIN = 2.2, TO_STAND = 2.4, OPEN = 1.6;
/** The landing: so far after the fork of a flight that goes elsewhere, and of a go-around, which begins so far before the runway. In between the go-around is level. What was booked lands so far past the end of the line, so that no two landings are on it. */
const PAST = 1.3, LANDS = 3.4, ROUND = 4.3, BEFORE_RUNWAY = 0.9, LEVEL: [number, number] = [1.2, 2.1];
/** So far along its branch the aircraft is at once, for the branch to be seen behind it. */
const CLEAR = 1;
/** From the take-off of a line that ended at a stand to the one of the line that begins there. */
const LAP = AGAIN + 3.2;
/** Each rejection has its own canonical place before the take-off: the order of the places is the order of the flight. */
const rejectedAt = (i: number): number => gateAt.to - 2 ** -(i + 1);
/** Where the taxi goes on after so many rejections. */
export const taxiAfter = (n: number): number => (n ? rejectedAt(n - 1) + 0.25 * (gateAt.to - rejectedAt(n - 1)) : TAXI_OUT);

/** The rejections since the aircraft last left a stand, and those before. */
export function rejections(s: Snapshot): { earlier: string[]; rejected: string[] } {
  const all = live.rejections(s) ?? [], off = Date.parse(live.figures(s)?.offBlocksAt ?? ''), earlier = all.filter((at) => Date.parse(at) < off);
  return { earlier, rejected: all.slice(earlier.length) };
}
/** How often the flight has left its line: a place kept before the last time is of another line. */
export const forksOf = (s: Snapshot): number => (live.rejections(s)?.length ?? 0) + leavesOf(s).length;

const ms = (at: string | null | undefined): number => Date.parse(at ?? '');
const LEGS: Record<string, readonly [GateId, GateId]> = { climb: ['to', 'toc'], cruise: ['toc', 'tod'], descent: ['tod', 'ld'], approach: ['tod', 'ld'] };
/** Where on the plan the flight was when the pilot said it: in the leg it had then, by its time since the take-off against the plan's. No top that is told or taken back later moves it. */
function saidAt(s: Snapshot, { saidAt: said, stage }: GoingTo): number {
  const times = live.plan(planned(s))?.times, all = { to: times?.takeOff, toc: times?.topOfClimb, tod: times?.topOfDescent, ld: times?.landing }, gone = ms(said) - ms(live.takeOffAt(s)), after = (id: keyof typeof all) => ms(all[id]) - ms(all.to);
  const [from, to] = LEGS[stage ?? ''] ?? (gone >= after('tod') ? LEGS.descent : gone >= after('toc') ? LEGS.cruise : LEGS.climb), share = (gone - after(from as 'to')) / (after(to as 'to') - after(from as 'to'));
  // The landing on its branch is then past every place of that leg.
  return gateAt[from] + (Number.isFinite(share) ? Math.min(0.9, Math.max(0.15, share)) : 0.5) * (gateAt[to] - gateAt[from]);
}
/** So near its airport a flight counts as arrived there, whatever airport the ground under it is said to be of. In NM, as the core has it. */
const ARRIVED = 10;
/** How far it was from the booked airport: an interrupted flight by where it was last seen. */
function toBooked(s: Snapshot): number | null | undefined {
  const i = live.interruption(s), was = i?.lastSeen, end = live.planFixes(s)?.at(-1);
  return !i ? live.toGo(s) : was?.latitude == null || was.longitude === null || end?.lat == null || end.lon === null ? null : greatCircle({ lat: was.latitude, lon: was.longitude }, { lat: end.lat, lon: end.lon });
}
/** The landing at another airport than the booked one, with no word before it. */
function unsaid(s: Snapshot, ended: Ended | null | undefined): Leaves | null {
  const f = live.figures(s), booked = live.planTo(s) ?? live.start(s)?.to, now = live.stage(s) === 'taxiIn', to = ended?.airport ?? kept(s, 'onStand')?.airport ?? kept(s, 'taxiIn')?.airport ?? (now ? live.airportPlace(s)?.airport : null);
  // The debrief knows how it ended, and a flight parked elsewhere stays open.
  const elsewhere = ended !== undefined ? ended?.kind === 'returned' || ended?.kind === 'diverted' : now || live.interruption(s) ? (toBooked(s) ?? 0) > ARRIVED : !!live.staysOpen(s);
  if (live.goingTo(s) || !f?.landedAt || !to || !booked || to === booked || !elsewhere) return null;
  const top = Math.max(0, ...live.profile(s)?.flatMap(({ at, heightFt }) => (heightFt !== null && ms(at) < ms(f.landedAt) ? [heightFt] : [])) ?? []);
  // One that never came to its level left the plan in the climb.
  const level = live.plan(s)?.initialAltitudeFt, climbed = !live.stages(s)?.some((e) => e.id === 'cruise') && level && top ? Math.min(0.95, top / level) : null;
  return { kind: to === (live.planFrom(s) ?? live.start(s)?.from) ? 'back' : 'elsewhere', at: climbed === null ? gateAt.tod - 0.1 : gateAt.to + climbed * (gateAt.toc - gateAt.to), time: null, to, booked, unsaid: true };
}
/** Every fork in the air, each later than the one before it, so that the place of the flight never goes back. */
export function leavesOf(s: Snapshot, ended?: Ended | null): Leaves[] {
  const going = live.goingTo(s), all: Leaves[] = (live.goArounds(s) ?? []).map((time) => ({ kind: 'around', at: gateAt.ld - BEFORE_RUNWAY, time })), last = unsaid(s, ended);
  if (going) all.splice(all.filter((x) => !(ms(x.time) > ms(going.saidAt))).length, 0, { kind: going.kind, at: saidAt(s, going), time: going.saidAt, to: going.airport, booked: going.booked });
  if (last) all.push(last);
  let before = 0;
  return all.map((x) => ({ ...x, at: before = x.at > before ? x.at : (before + gateAt.ld) / 2 }));
}
/** Where the aircraft is at once on a branch. */
const begun = (x: Leaves): number => x.at + (CLEAR / (x.kind === 'around' ? ROUND : LANDS)) * (gateAt.ld - x.at);
/** Where a flight stands that is only known by its last stage: not before what it did. */
export function restsAt(s: Snapshot, at: number): number {
  const x = leavesOf(s).at(-1), { length } = rejections(s).rejected;
  return x && at > gateAt.to && at < gateAt.ld ? Math.max(at, begun(x)) : length && at > gateAt.off && at < gateAt.to ? Math.max(at, taxiAfter(length)) : at;
}
/** On its branch: by the time since the fork and the time left. Null where the flight has not left its line in the air. */
export function branchPlace(s: Snapshot, last: number | null): Place | null {
  const x = leavesOf(s).at(-1);
  if (!x || x.unsaid) return null;
  const left = live.toGoMinutes(s), from = begun(x), been = Math.max(0, ms(live.simReadAt(s) ?? live.now(s)) - ms(x.time)) || 0;
  if (left == null) return { at: Math.min(gateAt.ld, Math.max(from, last ?? from)), placed: false };
  const whole = been + left * 60000;
  return { at: from + (whole > 0 ? been / whole : 1) * (gateAt.ld - from), placed: true };
}
/** The forks with their canonical places, for what lies between them by its time. */
export const forkTimes = (s: Snapshot, ended?: Ended | null): [string | null, number][] => [...rejections(s).rejected.map((at, i): [string, number] => [at, rejectedAt(i)]), ...leavesOf(s, ended).map((x): [string | null, number] => [x.time, x.at])];

/** The stand it came back to, as it was read there; null where none was. */
export function standAfter(s: Snapshot, rejected: readonly string[]): string | null {
  const stand = kept(s, 'prepare');
  return stand?.at && rejected.length && Date.parse(stand.at) > Date.parse(rejected.at(-1)!) ? stand.name : null;
}
/** It was rejected and never flew. */
export const neverFlew = (s: Snapshot): boolean => { const f = live.figures(s); return !!live.rejections(s)?.length && !f?.takeOffAt && !f?.landedAt; };
/** `parked`: it is back at a stand, whether its name was read or not. */
export function forkOf(s: Snapshot, parked: boolean, { page, ended }: { page?: Page; ended?: Ended | null } = {}): Fork | null {
  const { earlier, rejected } = rejections(s), air = leavesOf(s, ended), last = page?.last && page.last.flight === live.flightId(s) ? page.last : null, was = last?.forks ?? 0, now = forksOf(s);
  if (!earlier.length && !rejected.length && !air.length) return null;
  // Where its stands were not read nobody knows which of them were between two stands: each has a line of its own.
  const stand = live.keptPlaces(s)?.find((p) => p.stage === 'taxiOut' && Date.parse(p.at ?? '') <= Date.parse(earlier[0]))?.name ?? 'Parked';
  return { base: earlier.length * LAP, rejected, stand: parked && rejected.length ? standAfter(s, rejected) ?? 'Parked' : null, air, plan: heightsOf(planned(s)), least: !last || was > now ? undefined : last.drawn ?? last.at, ...(ended !== undefined && earlier.length && { before: { rejected: earlier, stand } }) };
}

/** Each canonical place that has one of its own in the drawing, with that. `lands`: where each fork in the air had the landing before it. */
function places(f: Fork): { points: Heights; lands: number[] } {
  const again = AGAIN * f.rejected.length, points: Heights = [[TAXI_OUT, TAXI_OUT], ...f.rejected.map((_, i): [number, number] => [rejectedAt(i), gateAt.to + AGAIN * i]), [gateAt.to, gateAt.to + again]], lands = [gateAt.ld + again];
  f.air.forEach((x, i) => {
    const land = lands.at(-1)!, at = x.kind === 'around' ? land - BEFORE_RUNWAY : f.air[i - 1]?.kind === 'around' ? points.at(-1)![1] + LEVEL[1] : x.unsaid ? land - LANDS : x.at + again;
    points.push([x.at, at]);
    lands.push(at + (x.kind === 'around' ? ROUND : LANDS));
  });
  return { points: [...points, [gateAt.ld, lands.at(-1)!]], lands };
}
/** From a canonical place to the one that is drawn. It rises all the way. */
export function drawnAt(f: Fork | null | undefined): (at: number) => number {
  if (!f) return (at) => at;
  const { points, lands } = places(f);
  return (at) => f.base + (at <= TAXI_OUT ? at : at >= gateAt.ld ? at - gateAt.ld + lands.at(-1)! : along(points, at)!);
}
/** After a rejection, until it is lined up again or back at a stand and leaves it: nobody knows what comes. */
export const isOpen = ({ fork: f, aircraft }: Pick<LineModel, 'fork' | 'aircraft'>): boolean => !!f?.rejected.length && (f.stand !== null || aircraft.at < gateAt.to);

const camera = (rise: number, [from, to]: [number, number], [a, b]: [number, number] = [from, to]): LineModel['camera'] => ({ from, to, rise, near: { from: a, to: b, rise } });
const PLANNED = ['toc', 'tod', 'ld', 'on'] as const, SAYS = { around: ['go-around', 'Go-around'], back: ['return', 'Turned back'], elsewhere: ['divert', 'Diverted'] } as const;
const stop = (id: LineNode['id'], at: number, icon: string, label: string, more: Partial<LineNode> = {}): LineNode => ({ id, at, icon, label, note: null, time: null, state: 'done', above: false, ...more });
const seen = (at: string | null): LineNode['time'] => at === null ? null : { at, kind: 'seen' };
/** A top that was not seen before the flight went elsewhere is not on its line. */
const stays = (n: LineNode, going: Leaves | undefined): boolean => !going || (n.id !== 'toc' && n.id !== 'tod') || (n.time?.kind === 'seen' && n.at <= going.at);
export const goingLine = (line: LineModel): LineModel => { const going = line.fork?.air.find((x) => x.kind !== 'around'); return going ? { ...line, nodes: line.nodes.filter((n) => stays(n, going)) } : line; };

/** The line as it is drawn: each stop, stretch and mark at its place, the branch the flight is on, and what of the plan stays beside it. */
export function forked(line: LineModel): LineModel {
  const f = line.fork, { rise } = line.camera;
  // A step before the flight has its own stop, on the line it began with.
  if (!f || (f.stand !== null && line.nodes.some((n) => n.at < AT_STAND && ['working', 'turn', 'failed'].includes(n.state)))) return line;
  const on = drawnAt(f), n = f.rejected.length, open = isOpen(line), back = f.stand !== null, here = line.aircraft.at, { lands } = places(f), again = AGAIN * n, last = f.air.at(-1), going = f.air.find((x) => x.kind !== 'around'), flies = here < gateAt.ld;
  const fork = last ? on(last.at) : on(rejectedAt(n - 1)), landing = on(gateAt.ld), at = back ? fork + TO_STAND : Math.max(on(here), Math.min(f.least ?? -Infinity, flies ? landing - 0.05 : landing + gateAt.on - gateAt.ld));
  // What ends or begins at the aircraft stays at it.
  const to = (x: number) => (x === here ? at : x < here ? Math.min(on(x), at) : Math.max(on(x), at));
  let arounds = 0;
  const stops = [
    ...(f.before ? [stop('standBefore', AT_STAND, 'stand', f.before.stand), ...f.before.rejected.map((time, i) => stop(`rejected${n + i + 1}`, gateAt.to + i * LAP, 'x', 'Rejected', { time: seen(time) }))] : []),
    ...f.rejected.map((time, i) => stop(`rejected${i + 1}`, on(rejectedAt(i)), 'x', 'Rejected', { time: seen(time) })),
    ...f.air.map((x) => stop(x.kind === 'around' ? `around${++arounds}` : 'turn', on(x.at), SAYS[x.kind][0], SAYS[x.kind][1], { time: seen(x.time), above: x.kind !== 'around' })),
    ...(back ? [stop('stand', at, 'stand', f.stand!, { state: 'at' })] : []),
  ];
  const behind = open ? line.nodes.filter((x) => x.at >= AT_STAND && x.at <= TAXI_OUT) : line.nodes, nodes = [...behind.map((x) => ({ ...x, at: on(x.at), ...(going && x.id === 'ld' && { note: going.to! }) })), ...stops].sort((a, b) => a.at - b.at);
  const start = f.before ? AT_STAND : on(open ? Math.max(line.start, back ? BEFORE : line.start) : line.start);
  const stretches = open ? [
    { from: start, to: at, kind: 'flown' as const, label: null }, ...line.stretches.filter((x) => x.kind === 'flownOffline').map((x) => ({ ...x, from: to(x.from), to: to(x.to) })),
    ...(back ? [] : [{ from: at, to: at + OPEN, kind: 'aheadUnknown' as const, label: null }]),
  ] satisfies LineStretch[] : line.stretches.map((x) => ({ ...x, from: x.from === line.start ? start : to(x.from), to: to(x.to) }));
  // What was planned at the last fork. A rejected take-off is on its plan again with the next one, a go-around with its landing.
  // Elsewhere it stays, whatever comes after that.
  const off = going ?? (flies ? last : undefined), leaves = off ? on(off.at) : fork, by = !off ? fork - gateAt.to : off === f.air[0] && going ? leaves - off.at : f.base + lands[f.air.indexOf(off)] - gateAt.ld;
  const turns = Math.max(leaves, gateAt.tod + by), plannedLd = gateAt.ld + by, booked = going ? Math.max(plannedLd, landing + gateAt.on - gateAt.ld + PAST) : plannedLd;
  const beyond = (x: number) => (x + by <= turns ? x + by : x + by >= plannedLd ? x + by - plannedLd + booked : turns + ((x + by - turns) * (booked - turns)) / (plannedLd - turns));
  const left = !(open || off) || !f.plan.length ? null : {
    from: leaves, to: off && !going ? leaves + BEFORE_RUNWAY + 2 : beyond(gateAt.on), heights: f.plan.map(([x, h]): [number, number] => [beyond(x), h]),
    nodes: PLANNED.filter((id) => gateAt[id] + by > leaves + 0.05 && (!off || (going ? id !== 'on' : id === 'ld'))).map((id) => ({ ...stop(`left-${id}`, beyond(gateAt[id]), drawn[id].icon, drawn[id].label), above: drawn[id].above, note: id === 'ld' ? off?.booked ?? null : null, state: 'ahead' as const })),
  };
  const recorded = f.recorded && line.heights.length > 0, height = along(f.plan, going?.at ?? 0) ?? 0, was = recorded && going ? along(line.heights, going.at) : null, scale = was ? Math.min(1, height / was) : 1;
  const { from, to: until } = line.camera, whole = from < 0 && until > gateAt.on, shift = f.base + (last && !flies ? landing - gateAt.ld : again);
  return {
    ...line, nodes, start, stretches, left, aircraft: { ...line.aircraft, at }, away: line.away && { ...line.away, at: to(line.away.at) },
    marks: open ? [] : line.marks.map((m) => ({ ...m, at: to(m.at) })),
    winds: line.winds.filter((w) => !open || !w.plan).map((w) => { const mid = (w.from + w.to) / 2, away = w.plan ? on(mid) - mid : at - here; return { ...w, from: w.from + away, to: w.to + away }; }),
    heights: open ? [[start, 0], [at + OPEN, 0]] : (recorded ? line.heights : f.plan).map(([x, h]) => [recorded || !last ? on(x) : x <= f.air[0].at ? on(x) : x + on(f.air[0].at) - f.air[0].at, h * scale]),
    branches: recorded || !f.plan.length ? [] : f.air.map((x) => { const y = on(x.at); return { at: y, heights: x.kind === 'around' ? [[y + LEVEL[0], 0.55], [y + LEVEL[1], 0.55], [y + ROUND, 0]] : [...(height < 0.3 ? [[y + CLEAR, 0.3] as [number, number]] : []), [y + LANDS, 0]] }; }),
    own: back ? 'stand' : open ? `rejected${n}` : last && flies ? (last.kind === 'around' ? `around${arounds}` : 'turn') : line.own,
    camera: back ? camera(rise, [fork - 3.5, fork + 3.9], [fork - 0.8, fork + 3.2]) : open ? camera(rise, [fork - 3.4, fork + 3.9], [fork - 2.3, fork + 2])
      : whole ? { from: f.before ? from : on(from), to: Math.max(on(until), going && left ? booked + PAST : 0), rise }
        : last && last.kind !== 'around' ? camera(rise, [fork - 4.3, fork + 7], flies ? [fork - 1.6, fork + 4.4] : [fork - 0.7, fork + 6.8]) : last && flies ? camera(rise, [fork - 3.5, fork + 7.7], [fork - 1.1, fork + 5.1])
          : n && here === gateAt.to ? camera(rise, [at - 4.7, at + 4], [at - 2.7, at + 1.8]) : { from: from + shift, to: until + shift, rise },
  };
}

const often = (n: number, one: string, many: string): string[] => (n ? [`after ${n > 1 ? `${n} ${many}` : one}`] : []);
/** What the branches are, for who can't see them. `to`: the airport the line is said to go to already. */
export function forkSaid(f: Fork | null | undefined, from: string | null, to: string | null): string {
  const going = f?.air.find((x) => x.kind !== 'around'), told = going?.to === to, said = !going || (told && going.kind === 'back' && from === to) ? [] : [`${going.kind === 'back' ? 'turned back' : 'diverted'}${told ? '' : ` to ${going.to}`}`];
  return !f ? '' : [...often(f.rejected.length + (f.before?.rejected.length ?? 0), 'a rejected take-off', 'rejected take-offs'), ...often(f.air.filter((x) => x.kind === 'around').length, 'a go-around', 'go-arounds'), ...said].map((x) => `, ${x}`).join('');
}
