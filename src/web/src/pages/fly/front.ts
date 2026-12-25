// Holds which ask the pilot brought forward, and that they put the page's own ask for the sim away. Both are this page's alone.
import { useState } from 'react';
import { frontNow, marksOf, sameMarks, type Marks } from '../../stage/front.ts';
import type { Told } from '../registry.ts';

export interface Front {
  ask: string | null;
  /** The flight whose ask for the sim was put away. */
  later: string | null;
  bring: (ask: string) => void;
  putAway: (flight: string) => void;
}
export function useFront(told: Told | null): Front {
  const [held, setHeld] = useState<{ ask: string | null; later: string | null; marks: Marks | null }>({ ask: null, later: null, marks: null });
  const now = told && marksOf(told), was = held.marks, moved = !!now && (!was || !sameMarks(was, now));
  // In the same drawing, so that the ask that was in front is never seen beside what took its place.
  const next = moved ? { ...held, ask: was ? frontNow(held.ask, was, now) : null, marks: now } : held;
  if (moved) setHeld(next);
  return {
    ask: next.ask, later: next.later,
    bring: (ask) => setHeld((h) => ({ ...h, ask, later: ask === 'sim' ? null : h.later })),
    putAway: (flight) => setHeld((h) => ({ ...h, later: flight, ask: h.ask === 'sim' ? null : h.ask })),
  };
}
