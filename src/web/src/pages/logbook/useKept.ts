// A choice inside a page of the Logbook. It is there again when the pilot goes a step down and comes back; a tab that is pressed begins anew.
import { useContext, useLayoutEffect, useState } from 'react';
import { BookContext } from '../../book.ts';

/** As useState. `name` is one of its own on the page. */
export function useKept<T>(name: string, first: T): [T, (next: T) => void] {
  const choices = useContext(BookContext)?.kept.choices, [value, set] = useState<T>(() => {
    const kept = choices?.get(name);
    // After a reload it comes out of the browser's history: only a value of the same kind is taken.
    return choices?.has(name) && (kept === null || first === null || typeof kept === typeof first) ? kept as T : first;
  });
  return [value, (next) => { choices?.set(name, next); set(() => next); }];
}

/** For a page that reads something of its own: `reading` until it is there, or can't be read. The way back then waits with the height and the focus until none of the page's parts reads any more. */
export function useReading(reading: boolean): void {
  const now = useContext(BookContext)?.kept, [kept] = useState(now);
  useLayoutEffect(() => {
    if (!kept) return;
    if (reading) { kept.reading = (kept.reading ?? 0) + 1; return () => { kept.reading!--; }; }
    // What stands inside of this one has counted itself before.
    if (!kept.reading) { kept.ready?.(); delete kept.ready; }
  }, [kept, reading]);
  useLayoutEffect(() => () => { delete kept?.ready; }, [kept]);
}
