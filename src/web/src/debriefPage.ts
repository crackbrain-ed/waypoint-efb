// What the new debrief gets from the page around it: which flight is open, how it is read, and the ways out of it. The presses that go to the
// core have their place in the maps.
import { createContext } from 'react';
import type { Debrief } from './state.ts';

export interface OpenDebrief {
  /** The flight whose debrief is open; null on the page of the flight itself. */
  id: string | null;
  load: (flightId: string) => Promise<Debrief>;
  /** Back to where it was opened. */
  close: () => void;
  /** After "Fly on from here": to Fly, for the next flight. */
  flyOn: () => void;
}
export const DebriefContext = createContext<OpenDebrief | null>(null);
