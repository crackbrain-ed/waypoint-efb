// The flight page where something is missing, for the gallery and the tests: no sim, a silent one, a stage nobody can tell, a flight that is
// not saved, and a fuel that can't be read. Every state is what the core sends in it.
import type { Snapshot, Value } from '../state.ts';
import { at, called } from './awayViews.ts';

const all = (s: Snapshot): Value[] => Object.values(s.values);
export function simOff(s: Snapshot): Snapshot {
  Object.assign(s.sim, { state: 'off', name: null, flightLoaded: false });
  s.tools = s.tools?.map((t) => (t.id === 'msfs2024' ? { ...t, state: 'notRunning' } : t)) as Snapshot['tools'];
  s.stage = { id: null, since: null, reason: 'simOff' };
  s.recorder.state = 'waiting';
  for (const v of all(s)) Object.assign(v, { value: null, state: 'unavailable', at: null, reason: 'simOff' });
  Object.assign(s.flight!, { place: null, altimeter: undefined });
  return s;
}
/** Nothing was read for so many seconds. */
export function silence(s: Snapshot, seconds = 130): Snapshot {
  const at = new Date(Date.parse(s.now) - seconds * 1000).toISOString();
  Object.assign(s.sim, { state: 'noData', since: at, lastSampleAt: at });
  s.recorder.state = 'waiting';
  for (const v of all(s)) if (v.state === 'ok') Object.assign(v, { state: 'stale', at });
  return s;
}
/** Silent for so long that the core asks whether it crashed. */
export function hung(s: Snapshot): Snapshot {
  silence(s).flight!.hungAsk = { since: s.sim.lastSampleAt! };
  return s;
}
export function ambiguous(s: Snapshot): Snapshot {
  s.stage = { id: null, since: null, reason: 'ambiguous' };
  s.flight!.warning = null;
  return s;
}
export function unsaved(s: Snapshot, problem: string = 'store-unreadable'): Snapshot {
  Object.assign(s.recorder, { state: 'failed', problem });
  return s;
}
/** The core says it of each service it does not ask. */
export function settingsGone(s: Snapshot): Snapshot {
  s.plugins = [{ id: 'own.1', reason: "Example Tracker is not used while your settings are not read." }] as unknown as Snapshot['plugins'];
  return s;
}
function noFuel(s: Snapshot): Snapshot {
  Object.assign(s.flight!.place!, { planFuelHereKg: null });
  return s;
}
/** The tracker stopped in flight. */
function trackerGone(s: Snapshot): Snapshot {
  s.flight!.trackerGone = { since: new Date(Date.parse(s.now) - 120000).toISOString() };
  return s;
}
/** `flight`: a cruise on the network. */
export const missingViews = (flight: () => Snapshot) => ({
  nosim: (): [Snapshot, boolean] => [simOff(flight()), false], silent: (): [Snapshot, boolean] => [silence(flight()), false], hung: (): [Snapshot, boolean] => [hung(flight()), false], untold: (): [Snapshot, boolean] => [ambiguous(flight()), false],
  unsavedAway: (): [Snapshot, boolean] => [unsaved(at('away')), false], unsavedCalled: (): [Snapshot, boolean] => [unsaved(called(at('planWaits'))), false],
  unsaved: (): [Snapshot, boolean] => [unsaved(flight()), false], nofuel: (): [Snapshot, boolean] => [noFuel(flight()), false], trackerGone: (): [Snapshot, boolean] => [trackerGone(flight()), false],
});
