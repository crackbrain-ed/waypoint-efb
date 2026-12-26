// The profile strip with a plan, ported from the plan mode of design-system/tools/profile-strip.mjs: the outline
// from the plan's fixes, the stage names under their parts and the events, planned, actual and estimated. Heights
// are for drawing only; the words come from recorded times and the plan's.
import { delayText } from './plan.ts';
import { levels, type Scale } from './ui/lib/profile.ts';
import type { PlanFix, PlanTimes, StageId } from './state.ts';

/** The stage reads a recording by the same rules. */
export { fieldAltitude, levels, probeAt } from './ui/lib/profile.ts';

const MINUTE = 60000;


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

const round = (n: number) => Math.round(n * 100) / 100;

