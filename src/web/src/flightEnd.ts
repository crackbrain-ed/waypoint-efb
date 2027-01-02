// Where a flight stands at its end, as the core tells it. Whoever asks whether a flight is over asks here.
import type { RecentFlight, Snapshot } from './state.ts';

/** `parkedElsewhere`: it goes on until the pilot ends it. `reportOpen`: over, and its report still waits. `putAway`: the pilot flew on, or finished it without its report. */
export type FlightEnd = 'goesOn' | 'interrupted' | 'parkedElsewhere' | 'reportOpen' | 'ended' | 'putAway' | 'incomplete';

/** Null without a flight. */
export function endOf({ flight }: Snapshot): FlightEnd | null {
  if (!flight) return null;
  if (flight.status === 'open') return flight.staysOpen ? 'parkedElsewhere' : 'goesOn';
  if (flight.status !== 'completed') return flight.status;
  return flight.closed ? 'putAway' : flight.endOpen ? 'reportOpen' : 'ended';
}

const isOneOf = (...ends: (FlightEnd | null)[]) => (s: Snapshot): boolean => ends.includes(endOf(s));
/** It is not over: also one that has not moved yet, and one parked elsewhere. */
export const stillOpen = isOneOf('goesOn', 'parkedElsewhere');
/** The aircraft is parked at the end of the flight, over or not. */
export const parkedAtEnd = isOneOf('parkedElsewhere', 'reportOpen', 'ended', 'putAway');
/** It is over and its page stands: what is asked at the stand can be answered. */
export const overOnStand = isOneOf('reportOpen', 'ended');

/** wayPoint put it away by itself: nothing of it is open any more, and its page stays. */
export const allOver = (s: Snapshot): boolean => overOnStand(s) && !!s.flight!.allOver;
/** The flight was put away, and something of the end still goes on. */
export const finishing = (s: Snapshot): boolean => !!s.finishing;
/** A restart of wayPoint would cut something of a flight: what waits for its end waits on. The core asks the same (Snapshot.FlightOpen). */
export const flightOpen = (s: Snapshot): boolean => finishing(s) || (overOnStand(s) && !allOver(s)) || endOf(s) === 'interrupted' || (stillOpen(s) && !!(s.flight!.start || s.flight!.active));
/** As the pages are that show no flight: one that was put away is none to them. */
export const withoutPutAway = (s: Snapshot): Snapshot => (endOf(s) === 'putAway' ? { ...s, flight: null } : s);

/** A finished flight has a debrief, and so has one that was stopped after its take-off. */
export const hasDebrief = ({ status, ended }: RecentFlight): boolean => status === 'completed' || !!ended;
