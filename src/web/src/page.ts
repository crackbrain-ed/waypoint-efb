// Which page a snapshot shows.
import { isOver } from './flightScreen.ts';
import type { Snapshot } from './state.ts';

/** Four places, and the events, which are under Fly. The first four ids are what Fly shows. */
export type PageId = 'flight' | 'debrief' | 'start' | 'firstRun' | 'flows' | 'logbook' | 'settings' | 'events';
export type OwnPage = 'flows' | 'logbook' | 'settings' | 'events';

export function pageFor(snapshot: Snapshot | null, openedDebrief: string | null, view: OwnPage | null = null): PageId {
  // Flows, the Logbook, Settings and the events are the pilot's own choice, during a flight too. A debrief opened from the Logbook
  // stands over it.
  if (view === 'logbook' && openedDebrief) return 'debrief';
  if (view) return view;
  // The empty shell and its connection banner.
  if (!snapshot) return 'flight';
  const { flight } = snapshot;
  const takes = !!flight && (flight.status === 'interrupted' || (flight.status === 'open' && (!!flight.start || flight.active)));
  // A started flight keeps its page: first run was done before it, so "not stored" only means the settings are unread.
  if (takes && flight.start) return 'flight';
  // A flight that records by itself waits for the first run; it goes on in the background.
  if (snapshot.setup && !snapshot.setup.stored) return 'firstRun';
  if (takes) return 'flight';
  if (openedDebrief) return 'debrief';
  if (flight && isOver(flight.status) && !flight.closed) return 'flight';
  return 'start';
}
