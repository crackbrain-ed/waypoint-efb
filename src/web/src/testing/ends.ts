// A snapshot with its flight at each kind of end the core tells.
import type { FlightEnd } from '../flightEnd.ts';
import type { Snapshot } from '../state.ts';

const over = { status: 'completed', closed: false } as const;
const ends: Record<FlightEnd, Partial<NonNullable<Snapshot['flight']>>> = {
  goesOn: { status: 'open', closed: false },
  interrupted: { status: 'interrupted', closed: false },
  parkedElsewhere: { status: 'open', closed: false, staysOpen: 'Parked at XEXC, not XEXB.' },
  reportOpen: { ...over, endOpen: true },
  ended: over,
  putAway: { status: 'completed', closed: true, endOpen: true },
  incomplete: { status: 'incomplete', closed: false },
};

/** What `ask` says at each kind of end. */
export function atEachEnd<T>(s: Snapshot, ask: (s: Snapshot) => T): Record<FlightEnd, T> {
  const { staysOpen: _, endOpen: __, ...flight } = s.flight!;
  return Object.fromEntries(Object.entries(ends).map(([kind, end]) => [kind, ask({ ...structuredClone(s), flight: { ...structuredClone(flight), ...end } })])) as Record<FlightEnd, T>;
}
