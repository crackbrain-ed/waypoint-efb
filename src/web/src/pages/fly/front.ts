// Holds which ask the pilot brought forward, and that they put the page's own ask for the sim away. Both are this page's alone.
import { useState } from 'react';
import { frontNow, marksOf, sameMarks, type Marks } from '../../stage/front.ts';
import { live } from '../../wire/select.ts';
import type { Told } from '../registry.ts';

export interface Front {
  ask: string | null;
  /** The flight whose ask for the sim was put away. */
  later: string | null;
  /** In an emergency: the flight whose whole page is shown, and the airport gone on to. */
  everything: string | null; near: string | null;
  look: (at: Pick<Front, 'near'> | Pick<Front, 'everything'>) => void;
  bring: (ask: string) => void;
  putAway: (flight: string) => void;
}
export function useFront(told: Told | null): Front {
  const [held, setHeld] = useState<{ ask: string | null; later: string | null; everything: string | null; near: string | null; from: string | null; marks: Marks | null }>({ ask: null, later: null, everything: null, near: null, from: null, marks: null });
  const now = told && marksOf(told), was = held.marks, moved = !!now && (!was || !sameMarks(was, now));
  // In the same drawing, so that the ask that was in front is never seen beside what took its place.
  const next = moved ? { ...held, ask: was ? frontNow(held.ask, was, now) : null, marks: now } : { ...held }, from = (told && live.emergency(told)?.from) ?? null, other = from !== held.from;
  // What was looked at belongs to one emergency.
  if (other) Object.assign(next, { from, everything: null, near: null });
  if (moved || other) setHeld(next);
  return {
    ask: next.ask, later: next.later, everything: next.everything, near: next.near,
    look: (at) => setHeld((h) => ({ ...h, ...at })),
    bring: (ask) => setHeld((h) => ({ ...h, ask, later: ask === 'sim' ? null : h.later })),
    putAway: (flight) => setHeld((h) => ({ ...h, later: flight, ask: h.ask === 'sim' ? null : h.ask })),
  };
}
