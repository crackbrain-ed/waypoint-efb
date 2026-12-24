// The profile strip with a plan, ported from the plan mode of design-system/tools/profile-strip.mjs: the outline
// from the plan's fixes, the stage names under their parts and the events, planned, actual and estimated. Heights
// are for drawing only; the words come from recorded times and the plan's.
import { delayText } from './plan.ts';
import { levels, xOf, yOf, type Scale } from './ui/lib/profile.ts';
import type { PlanFix, PlanTimes, StageId } from './state.ts';
import { formatNumber, formatTime } from './viewModel.ts';

const MINUTE = 60000;
const APPROACH = 10 * MINUTE;
/** The level lines with their names: a flight level from FL100 up. */
export const levelLines = (field: number | null): { name: string; y: number }[] =>
  levels(field).map(({ feet, y }) => ({ name: feet < 10000 ? `${formatNumber(feet)} ft` : `FL${feet / 100}`, y }));

/** The share of the strip, in percent, that two labels pointing at each other need: a tablet's width. */
const ROOM_FOR_TWO = 28;

/** The design's labels of the two tops point at each other, which a short flight has no room for. */
export function levelAnchors(toc: number, tod: number): { toc: 'start' | 'end'; tod: 'start' | 'end' } {
  return tod - toc < ROOM_FOR_TWO ? { toc: 'end', tod: 'start' } : { toc: 'start', tod: 'end' };
}

export interface LabelMark {
  key: 'to' | 'toc' | 'tod' | 'ld';
  /** Where its point is, in percent of the chart. */
  x: number;
  anchor: 'start' | 'end';
  text: string;
  words: string;
}
export interface LabelPlace { row: 1 | 2; anchor: 'start' | 'end' }

const CHARACTER = 6.5;
const PLACING: LabelMark['key'][] = ['to', 'ld', 'toc', 'tod'];

/**
 * A place for each mark's label in a chart of `width` pixels: the first row or the second, so that no two labels
 * touch. A second row's label must not be crossed by the leader of a mark whose label is on the first.
 */
export function labelPlaces(marks: LabelMark[], width: number): Partial<Record<LabelMark['key'], LabelPlace>> {
  const places: Partial<Record<LabelMark['key'], LabelPlace>> = {};
  const taken: { row: number; from: number; to: number }[] = [];
  for (const mark of [...marks].sort((a, b) => PLACING.indexOf(a.key) - PLACING.indexOf(b.key))) {
    const other = mark.anchor === 'end' ? 'start' : 'end';
    const tries: LabelPlace[] = [{ row: 1, anchor: mark.anchor }, { row: 1, anchor: other }, { row: 2, anchor: mark.anchor }, { row: 2, anchor: other }];
    const span = ({ anchor }: LabelPlace) => {
      const w = Math.max(mark.text.length, mark.words.length) * CHARACTER;
      const at = ((mark.x + (anchor === 'end' ? -0.5 : 0.5)) / 100) * width;
      return anchor === 'end' ? { from: at - w, to: at } : { from: at, to: at + w };
    };
    const free = (place: LabelPlace) => {
      const { from, to } = span(place);
      if (from < 0 || to > width || taken.some((t) => t.row === place.row && from <= t.to && t.from <= to)) return false;
      return place.row === 1 || marks.every((m) => {
        const x = (m.x / 100) * width;
        return m.key === mark.key || places[m.key]?.row === 2 || x < from || x > to;
      });
    };
    const place = tries.find(free) ?? tries[tries.length - 1];
    places[mark.key] = place;
    taken.push({ row: place.row, ...span(place) });
  }
  return places;
}

export interface Actuals { off: string | null; to: string | null; toc: string | null; tod: string | null; ld: string | null; on: string | null }
type Key = keyof Actuals;
const keys: Key[] = ['off', 'to', 'toc', 'tod', 'ld', 'on'];

export interface PlanEvent {
  key: Key; plan: number;
  /** The recorded time where it has happened, else the estimate. */
  at: number;
  passed: boolean;
  /** It happened and wayPoint didn't see when: neither ahead nor estimated. */
  missed: boolean; words: string;
}

export interface PlanDrawing {
  scale: Scale;
  /** Time and height above the departure field. */
  outline: [number, number][];
  events: Record<Key, PlanEvent | null>;
  next: Key | null;
  stages: { id: StageId; name: string; x: number; state: 'done' | 'current' | 'upcoming'; tight: boolean; width: number }[];
  path: string;
}

const planned: Record<Key, keyof PlanTimes> = { off: 'offBlocks', to: 'takeOff', toc: 'topOfClimb', tod: 'topOfDescent', ld: 'landing', on: 'onBlocks' };

const parts: { id: StageId; name: string; from: Key; to: Key; width: number; tight: boolean }[] = [
  { id: 'taxiOut', name: 'Taxi out', from: 'off', to: 'to', width: 46, tight: true },
  { id: 'climb', name: 'Climb', from: 'to', to: 'toc', width: 34, tight: false },
  { id: 'cruise', name: 'Cruise', from: 'toc', to: 'tod', width: 39, tight: false },
  { id: 'descent', name: 'Descent', from: 'tod', to: 'ld', width: 48, tight: false },
  { id: 'approach', name: 'Approach', from: 'ld', to: 'ld', width: 56, tight: true },
  { id: 'taxiIn', name: 'Taxi in', from: 'ld', to: 'on', width: 38, tight: true },
];
const order: StageId[] = ['prepare', 'taxiOut', 'climb', 'cruise', 'descent', 'approach', 'taxiIn', 'onStand'];

/** The stage that can't be reached without the event. */
const behind: Record<Key, StageId> = { off: 'taxiOut', to: 'climb', toc: 'cruise', tod: 'descent', ld: 'taxiIn', on: 'onStand' };

export function events(
  times: PlanTimes, actual: Actuals, now: string, stage: StageId | null = null,
): { events: PlanDrawing['events']; next: Key | null } {
  const out = {} as PlanDrawing['events'];
  // What is still ahead is shifted by the delay of the last event passed, up to the top of descent.
  let delay = 0;
  for (const key of keys) {
    const plan = times[planned[key]];
    if (!plan) {
      out[key] = null;
      continue;
    }
    const done = actual[key];
    if (done && key !== 'ld' && key !== 'on') delay = Date.parse(done) - Date.parse(plan);
    const missed = !done && (keys.slice(keys.indexOf(key) + 1).some((later) => actual[later])
      || (stage !== null && order.indexOf(stage) >= order.indexOf(behind[key])));
    out[key] = { key, plan: Date.parse(plan), at: done ? Date.parse(done) : Date.parse(plan), passed: !!done, missed, words: '' };
  }
  const next = keys.find((key) => out[key] && !out[key]!.passed && !out[key]!.missed) ?? null;
  const started = keys.some((key) => actual[key]);
  for (const key of keys) {
    const e = out[key];
    if (!e) continue;
    const planIso = new Date(e.plan).toISOString();
    if (e.passed) {
      e.words = delayText(new Date(e.at).toISOString(), planIso);
      continue;
    }
    if (e.missed) {
      e.words = 'not recorded';
      continue;
    }
    e.at = e.plan + delay;
    const away = Math.round((e.at - Date.parse(now)) / MINUTE);
    if (!started) e.words = 'plan';
    else if (key === next && away >= 0 && away < 100) e.words = `in ${away} min`;
    else e.words = Math.round(delay / MINUTE) === 0 ? 'estimate' : `estimate, ${delayText(new Date(e.at).toISOString(), planIso)}`;
  }
  return { events: out, next };
}

/** The plan's climb, cruise and descent as a line, above the field the flight left from. */
export function outline(times: PlanTimes, fixes: PlanFix[], field: number): [number, number][] {
  const points: [number, number][] = [];
  const add = (time: string | null, height: number) => { if (time) points.push([Date.parse(time), height]); };
  add(times.offBlocks, 0);
  add(times.takeOff, 0);
  if (times.takeOff) {
    const takeOff = Date.parse(times.takeOff);
    for (const fix of fixes) {
      if (fix.altitudeFt === null || fix.minutesFromTakeOff === null || fix.minutesFromTakeOff <= 0) continue;
      points.push([takeOff + fix.minutesFromTakeOff * MINUTE, Math.max(0, fix.altitudeFt - field)]);
    }
  }
  const last = points.at(-1)?.[0] ?? 0;
  for (const time of [times.landing, times.onBlocks]) {
    if (time && Date.parse(time) > last) add(time, 0);
  }
  return points;
}

export function heightAt(points: [number, number][], time: number): number {
  const after = points.findIndex((p) => p[0] >= time);
  if (after === 0) return points[0][1];
  if (after < 0) return points.at(-1)?.[1] ?? 0;
  const [a, b] = [points[after - 1], points[after]];
  return a[1] + ((b[1] - a[1]) * (time - a[0])) / (b[0] - a[0]);
}

const round = (n: number) => Math.round(n * 100) / 100;

export function planDrawing(
  times: PlanTimes, fixes: PlanFix[], actual: Actuals, stage: StageId | null, now: string, field: number | null,
): PlanDrawing | null {
  if (!times.offBlocks || !times.onBlocks) return null;
  const { events: all, next } = events(times, actual, now, stage);
  const from = Math.min(Date.parse(times.offBlocks), all.off?.at ?? Infinity);
  const scale = { from, to: Math.max(from + MINUTE, Date.parse(times.onBlocks), all.on?.at ?? 0) };
  const line = outline(times, fixes, field ?? fixes.find((f) => f.altitudeFt !== null)?.altitudeFt ?? 0);
  const current = stage ? order.indexOf(stage) : 0;
  const stages = parts.flatMap((part) => {
    const [a, b] = [all[part.from], all[part.to]];
    if (!a || !b) return [];
    const start = part.id === 'approach' || part.id === 'descent' ? (part.id === 'approach' ? b.at - APPROACH : a.at) : a.at;
    const end = part.id === 'descent' ? b.at - APPROACH : b.at;
    const index = order.indexOf(part.id);
    return [{
      id: part.id, name: part.name, width: part.width, tight: part.tight, x: round(xOf((start + end) / 2, scale)),
      state: index === current ? 'current' as const : index < current ? 'done' as const : 'upcoming' as const,
    }];
  });
  const path = line.map(([t, h], i) => `${i ? 'L' : 'M'}${round(xOf(t, scale) * 10)} ${round(yOf(h))}`).join('');
  return { scale, outline: line, events: all, next, stages, path };
}

/** The time to write beside an event: none for one that was missed, the plan's would read as when it happened. */
export const eventTime = (e: PlanEvent) => (e.missed ? '' : formatTime(new Date(e.at).toISOString()));

export const eventProbe = (name: string, e: PlanEvent) =>
  `${name}: plan ${formatTime(new Date(e.plan).toISOString())}, ${e.missed ? 'actual not recorded' : `${e.passed ? 'actual' : 'now expected'} ${eventTime(e)}`}`;
