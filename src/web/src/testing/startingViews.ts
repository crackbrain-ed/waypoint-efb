// The apps of a flight as the page is given them, by the views of their gallery scene. Every name of an app of the pilot's is invented.
import type { PlanAsk, Snapshot, StartingTool } from '../state.ts';
import { dispatchViews } from './dispatchViews.ts';
import { load } from './snapshots.ts';

type Name = Parameters<typeof load>[0];
const change = (name: Name, to: (s: Snapshot) => void = () => {}): Snapshot => { const s = load(name); to(s); return s; };
/** Booked, planned and filed: nothing is asked while the apps start. */
export const alone = (s: Snapshot): Snapshot => { for (const a of s.flight!.asks ?? []) if (a.state === 'current' || a.state === 'waiting') Object.assign(a, { state: 'seen', closedAt: s.now, fact: 'Example' }); return s; };
/** The one ask for what is missing, as the core words it. */
export function lacks(s: Snapshot, ids: string[], line: string, more: Partial<StartingTool> = {}, canRest = true): Snapshot {
  const run = s.flight!.starting!, rest: PlanAsk = { ...load('starting-one-refused').flight!.asks!.find((a) => a.id === 'startRest')!, state: 'current', title: 'Start the rest', line };
  for (const t of run.tools) Object.assign(t, ids.includes(t.id) ? { state: 'didntStart', why: 'notSeen', ...more } : { state: 'running', why: null });
  Object.assign(run, { live: false, held: false, sim: null, next: null, missing: ids, up: run.of - ids.length, canRest });
  s.flight!.asks = [rest, ...alone(s).flight!.asks!.filter((a) => a.id !== 'startRest')];
  for (const t of s.tools) if (ids.includes(t.id)) t.state = 'didntStart'; else if (run.tools.some((x) => x.id === t.id)) t.state = 'running';
  return s;
}
/** Twelve apps: five run, one starts, the rest wait. */
function twelve(s: Snapshot, failed = false): Snapshot {
  const run = s.flight!.starting!, more = Array.from({ length: 8 }, (_, i): StartingTool => ({ id: `example-${i}`, name: i === 4 ? 'Example Application with a very long name indeed' : `Example App ${i + 1}`, state: 'waiting', why: null }));
  run.tools = [...run.tools.slice(0, 2), ...more.slice(0, 5), ...run.tools.slice(2), ...more.slice(5)];
  run.tools.forEach((t, i) => Object.assign(t, { state: i < 5 ? 'running' : i === 5 ? 'starting' : 'waiting', why: null, afterSim: false }));
  if (failed) Object.assign(run.tools[1], { state: 'didntStart', why: 'refused' });
  Object.assign(run, { live: true, held: false, up: failed ? 4 : 5, of: 12, missing: failed ? [run.tools[1].id] : [] });
  return s;
}
const refused = () => lacks(load('starting-one-refused'), ['pegasus'], "Still to start: vAMSYS Pegasus. wayPoint started it, but didn't see it running. Look for its window.");

/** Twelve that are through, and one of them didn't start. */
function twelveRest(): Snapshot {
  const s = twelve(load('starting-one-refused')), id = s.flight!.starting!.tools[8].id;
  return lacks(s, [id], "Still to start: Pegasus. wayPoint started it, but didn't see it running. Look for its window.");
}

export const startingViews = {
  start: () => [alone(load('starting-tools')), false], failed: () => [refused(), false],
  // One has failed while the others go on, the sim that is waited for, and twelve apps.
  goes: () => [alone(load('starting-one-failed')), false], waits: () => [load('starting-waits-sim'), false], twelve: () => [alone(twelve(load('starting-tools'))), false], twelveRest: () => [twelveRest(), false], twelveFailed: () => [alone(twelve(load('starting-tools'), true)), false],
  notReady: () => [load('starting-sim-not-ready'), false], closed: () => [load('starting-sim-closed'), false], admin: () => [load('starting-ask'), false], many: () => [load('starting-gone'), false],
  unknown: () => [lacks(load('starting-one-refused'), ['vpilot'], "Still to start: vPilot. wayPoint doesn't know if it is running, so it started nothing.", { state: 'cantTell', why: null }), false],
  held: () => [load('starting-held-skipped'), false], just: () => [load('starting-just-fly'), false],
  // Something else is asked while they start, and all of them run.
  asked: () => [load('starting-tools'), false], through: () => [change('starting-tools', (s) => { alone(s); s.sim.state = 'off'; const run = s.flight!.starting!; for (const t of run.tools) Object.assign(t, { state: 'running', why: null }); Object.assign(run, { live: false, up: 4, of: 4, missing: [] }); for (const t of s.tools) if (run.tools.some((x) => x.id === t.id)) t.state = 'running'; }), false],
  // Another step is at work: the signs stand under Start, before the apps start, and with one that didn't.
  before: () => { const [s] = dispatchViews.plan() as [Snapshot, boolean]; s.flight!.starting = structuredClone(load('starting-held-booking').flight!.starting!); return [s, false]; },
  after: () => { const [s] = dispatchViews.plan() as [Snapshot, boolean]; s.flight!.starting = lacks(load('starting-tools'), ['pegasus'], '').flight!.starting!; return [s, false]; },
  lost: () => [alone(load('starting-tools')), true],
} satisfies Record<string, () => [Snapshot, boolean]>;
