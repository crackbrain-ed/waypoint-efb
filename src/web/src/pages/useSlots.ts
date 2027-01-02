import { useEffect, useRef, useState } from 'react';
import { counting, freeAt, slotsOf, type Counts, type Slot } from '../stage/debrief/held.ts';
import { inPlace } from '../ui/lib/inPlace.ts';

export function useInPlace<Q extends Counts>(rows: readonly Q[]): readonly Q[] {
  const was = useRef<readonly string[]>([]), now = inPlace(rows, counting, was.current);
  was.current = now.map((q) => q.key);
  return now;
}

/** An id for each row. A question that takes the place of another has that one's, so a button that both have keeps the focus. */
export function useRowIds(keys: readonly string[]): string[] {
  const was = useRef(new Map<string, string>()), count = useRef(0), now = new Map<string, string>(), free = [...was.current].filter(([key]) => !keys.includes(key)).map(([, id]) => id);
  for (const key of keys) now.set(key, was.current.get(key) ?? free.shift() ?? `row ${count.current++}`);
  was.current = now;
  return [...now.values()];
}

/** The rows around a countdown, and for a moment after it: the page then draws them in the places they had. */
export function useSlots<Q extends Counts>(rows: readonly Q[]): Slot<Q>[] | null {
  const was = useRef<Slot<Q>[] | null>(null), [, again] = useState(0), at = Date.now(), slots = was.current = slotsOf(was.current, rows, at), free = freeAt(slots, at);
  useEffect(() => { if (free === null) return; const timer = setTimeout(() => again((n) => n + 1), Math.max(0, free - Date.now())); return () => clearTimeout(timer); }, [free]);
  return slots;
}
