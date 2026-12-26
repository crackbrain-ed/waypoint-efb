// What stands around the open leg: the boxes under it with what each leaves out, and the header's one line. Pure.
import { type OpenLeg } from './openLeg.ts';
import type { Snapshot } from './state.ts';
import { hasPlan } from './viewModel.ts';
import { sectorCard, type SectorCardView } from './sectorWeather.ts';

/** "On this sector", in climb and cruise: what the sim has at the aircraft, then the plan's winds and the warnings up to the next gate. */
export function legSector(leg: OpenLeg, s: Snapshot, lost: boolean): SectorCardView | null {
  const flight = s.flight;
  if (!leg.here || flight?.status !== 'open') return null;
  return sectorCard(leg.here, flight.plan && hasPlan(flight.start?.scenario) ? flight.sector ?? null : 'noPlan', lost);
}

export const callsignOf = (s: Snapshot): string | null => s.flight?.plan?.callsign ?? s.flight?.values?.callsign?.value ?? null;

export interface Ends { from: string | null; to: string | null }

export function endsOf(s: Snapshot): Ends {
  const f = s.flight;
  return { from: f?.plan?.from ?? f?.start?.from ?? null, to: f?.plan?.to ?? f?.start?.to ?? null };
}

