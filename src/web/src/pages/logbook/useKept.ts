// A choice inside a page of the Logbook. It is there again when the pilot goes a step down and comes back; a tab that is pressed begins anew.
import { useContext, useState } from 'react';
import { BookContext } from '../../book.ts';

/** As useState. `name` is one of its own on the page. */
export function useKept<T>(name: string, first: T): [T, (next: T) => void] {
  const choices = useContext(BookContext)?.kept.choices, [value, set] = useState<T>(() => (choices?.has(name) ? choices.get(name) as T : first));
  return [value, (next) => { choices?.set(name, next); set(() => next); }];
}
