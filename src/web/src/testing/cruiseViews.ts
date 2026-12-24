// The flight in cruise as the page is given it, by the views of the gallery's scene: what the core says, and whether the core is lost.
import type { Snapshot, Value } from '../state.ts';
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
export const cruiseViews: Record<string, () => [Snapshot, boolean]> = {
  flying: () => [load('vatsim-cruise'), false], paused: () => [pause(load('vatsim-cruise')), false], lost: () => [load('vatsim-cruise'), true],
  offroute: () => [offRoute(load('vatsim-cruise')), false], free: () => [load('cruise'), false],
};
