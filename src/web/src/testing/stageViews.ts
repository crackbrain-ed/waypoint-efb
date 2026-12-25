// The flight as the page is given it in each stage, by the scenes of the gallery and their views: what the core says, and whether the core is lost.
import type { Snapshot, Value } from '../state.ts';
import { airportViews } from './airportViews.ts';
import { load } from './snapshots.ts';

function pause(s: Snapshot): Snapshot {
  s.sim.state = 'paused';
  // Read 2 minutes and a half ago.
  s.sim.since = s.sim.lastSampleAt = new Date(Date.parse(s.now) - 150000).toISOString();
  for (const v of Object.values(s.values) as Value[]) if (v.state === 'ok') Object.assign(v, { state: 'stale', at: s.sim.lastSampleAt });
  return s;
}
function offRoute(s: Snapshot): Snapshot {
  s.flight!.place = { cantTell: 'The aircraft is more than 50 nm from the plan route.' };
  return s;
}
/** Landed with a G, which the example flight does not have. */
function landed(s: Snapshot): Snapshot {
  Object.assign(s.flight!.figures.touchdown!, { g: 1.24, word: 'good', gReason: null, limit: { g: 1.75, source: 'Example', quality: 'general', general: true } });
  return s;
}
/** The aircraft has just reached the turbulence. */
function rough(s: Snapshot): Snapshot {
  s.flight!.warning = { kind: 'turbulence', near: 'XAAAE', fromNm: -4, toNm: 16, text: 'Severe turbulence' };
  return s;
}
type Views = Record<string, () => [Snapshot, boolean]>;
export const stageViews = {
  cruise: {
    flying: () => [load('vatsim-cruise'), false], paused: () => [pause(load('vatsim-cruise')), false], lost: () => [load('vatsim-cruise'), true],
    offroute: () => [offRoute(load('vatsim-cruise')), false], free: () => [load('cruise'), false],
  },
  stages: {
    stand: () => [load('plan-loading'), false], taxiOut: () => [load('vatsim-taxi-out'), false], climb: () => [load('vatsim-climb'), false],
    descent: () => [load('vatsim-descent'), false], approach: () => [load('vatsim-approach'), false], taxiIn: () => [landed(load('vatsim-taxi-in')), false],
    warned: () => [rough(load('vatsim-descent')), false],
  },
  light: Object.fromEntries((['sunset', 'sunrise', 'night', 'snow', 'fog', 'storms', 'old'] as const).map((name) => [name, () => [airportViews[name](), false]])),
} satisfies Record<string, Views>;
