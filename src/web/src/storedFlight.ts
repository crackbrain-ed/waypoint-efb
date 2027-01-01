// A flight from the Logbook, put into the shape of the open one from what was stored: its line, its stops and its light are made the same way.
import type { Debrief, Snapshot } from './state.ts';

const seen = (id: 'cruise' | 'descent', at: string | null) => (at ? [{ id, at, repeat: false }] : []);

/** The stored flight as a snapshot would have it, at the time it ended. What was not stored is not there, and nothing of the flight that is open now. */
export function storedFlight(s: Snapshot, d: Debrief): Snapshot {
  const p = d.plan, { figures: f } = d, none = { value: null, source: null, reason: null };
  const plan = p && {
    from: d.start?.from ?? '', to: d.start?.to ?? '', callsign: p.callsign, times: p.times, fixes: p.fixes, initialAltitudeFt: p.initialAltitudeFt, landingFuelKg: p.fuel.landingKg, blockFuelKg: p.fuel.blockKg, takeoffFuelKg: null, tripFuelKg: null,
    aircraftIcao: null, registration: null, alternate: null, converted: p.fuel.converted, originRunway: p.originRunway, destinationRunway: p.destinationRunway,
  };
  return {
    setup: s.setup, tools: s.tools, look: s.look, wallpaper: s.wallpaper, now: f.onBlocksAt ?? d.endedAt ?? f.landedAt ?? d.startedAt, source: d.source, sim: { ...s.sim, state: 'off', lastSampleAt: d.endedAt },
    stage: { ...s.stage, id: 'onStand' }, values: { ...s.values, simTime: undefined, aircraft: { value: d.type?.name ?? d.aircraft, at: null, state: 'ok' } },
    flight: {
      id: d.id, status: 'completed', startedAt: d.startedAt, endedAt: d.endedAt, active: false, start: d.start, figures: f, profile: d.profile, plan: plan ?? null,
      stages: [...seen('cruise', d.topOfClimbAt), ...seen('descent', d.topOfDescentAt)], values: { callsign: none, airline: none, aircraftType: none, registration: none, network: none }, asks: [], network: null, keptPlaces: d.keptPlaces, rejections: d.rejected?.map((r) => r.at), goArounds: d.goArounds, goingTo: d.goingTo,
    },
  } as unknown as Snapshot;
}
