import type { Snapshot } from '../state.ts';
import { load } from './snapshots.ts';

/** The Start page with a saved SimBrief name and a scanned aircraft list, as the Start card draws it for a plan. */
export const planned = (offer: Partial<NonNullable<Snapshot['offer']>> = {}) => {
  const snapshot = load('start-empty');
  snapshot.now = '2026-01-10T10:00:00Z';
  snapshot.setup = { ...snapshot.setup, simbrief: 'saved', featured: 'simbriefOffline' };
  snapshot.offer = {
    scan: 'read', aircraft: [], types: ['A319', 'A320', 'A321', 'A20N'], rememberedTypes: {}, callsign: null,
    departureTime: '2026-01-10T10:40:00+00:00', ...offer,
  };
  return snapshot;
};
export const entry = (registration: string, aircraftType: string | null, typeFrom: 'found' | 'remembered' | null = aircraftType ? 'found' : null) =>
  ({ registration, aircraftType, typeFrom, source: 'livery' as const, livery: null as string | null, airline: null as string | null });
