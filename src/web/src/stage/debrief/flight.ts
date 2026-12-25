// The flight a debrief is about. The one that has just ended is in the snapshot; one from the Logbook is put into the same shape from what
// was stored, so its line, its stops and its light are made the same way.
import type { Debrief, Snapshot } from '../../state.ts';
import { live } from '../../wire/select.ts';

/** The flight that has ended and is not closed yet: only that one has a report, an end of the connection and the ways on. */
export const ownEnded = (s: Snapshot): string | null => (live.status(s) === 'completed' && !live.closed(s) ? live.flightId(s) ?? null : null);

const seen = (id: 'cruise' | 'descent', at: string | null) => (at ? [{ id, at, repeat: false }] : []);

/** The stored flight as a snapshot would have it, at the time it ended. What was not stored is not there. */
export function storedFlight(s: Snapshot, d: Debrief): Snapshot {
  const p = d.plan, { figures: f } = d, none = { value: null, source: null, reason: null };
  const plan = p && {
    from: d.start?.from ?? '', to: d.start?.to ?? '', callsign: p.callsign, times: p.times, fixes: p.fixes, initialAltitudeFt: p.initialAltitudeFt, landingFuelKg: p.fuel.landingKg, blockFuelKg: p.fuel.blockKg, takeoffFuelKg: null,
    aircraftIcao: null, registration: null, alternate: null, converted: false,
  };
  return {
    ...s, now: f.onBlocksAt ?? d.endedAt ?? f.landedAt ?? d.startedAt, source: d.source, lists: undefined, pegasus: undefined, sim: { ...s.sim, state: 'off', lastSampleAt: d.endedAt },
    stage: { ...s.stage, id: 'onStand' }, values: { ...s.values, simTime: undefined, aircraft: { value: d.type?.name ?? d.aircraft, at: null, state: 'ok' } },
    flight: {
      id: d.id, status: 'completed', startedAt: d.startedAt, endedAt: d.endedAt, active: false, start: d.start, figures: f, profile: d.profile, plan: plan ?? null,
      stages: [...seen('cruise', d.topOfClimbAt), ...seen('descent', d.topOfDescentAt)], values: { callsign: none, airline: none, aircraftType: none, registration: none, network: none }, asks: [], network: null,
    },
  } as unknown as Snapshot;
}
