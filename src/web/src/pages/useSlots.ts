import { useEffect, useRef, useState } from 'react';
import { freeAt, slotsOf, type Counts, type Slot } from '../stage/debrief/held.ts';

/** The rows around a countdown, and for a moment after it: the page then draws them in the places they had. */
export function useSlots<Q extends Counts>(rows: readonly Q[]): Slot<Q>[] | null {
  const was = useRef<Slot<Q>[] | null>(null), [, again] = useState(0), at = Date.now(), slots = was.current = slotsOf(was.current, rows, at), free = freeAt(slots, at);
  useEffect(() => { if (free === null) return; const timer = setTimeout(() => again((n) => n + 1), Math.max(0, free - Date.now())); return () => clearTimeout(timer); }, [free]);
  return slots;
}
