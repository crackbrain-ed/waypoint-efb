// The page's only writer of the browser's storage: four choices of this window. Nothing of a flight, no name and no token is among them.
// Storage may be missing or closed, as in the sim's tablet: then a choice lasts as long as the page, and nothing is said.

/** What may be kept, and under which name. The start picture's is written before the page is there, by start.js and startPicture.ts. */
export const kept = {
  theme: { key: 'wl-theme', values: ['dark', 'light', 'windows'], as: 'local' },
  weatherFrom: { key: 'wl-weather-from', values: ['brief', 'metar'], as: 'local' },
  weatherTo: { key: 'wl-weather-to', values: ['brief', 'metar'], as: 'local' },
  started: { key: 'wl-started', values: ['1'], as: 'session' },
} as const;

type Kept = typeof kept;
export type KeptId = Exclude<keyof Kept, 'started'>;
export type KeptValue<Id extends keyof Kept> = Kept[Id]['values'][number];

/** Asked for at each use: where storage is closed, the property itself throws. */
const store = (as: 'local' | 'session'): Storage | null => {
  try { return (as === 'local' ? globalThis.localStorage : globalThis.sessionStorage) ?? null; } catch { return null; }
};

/** What was chosen while the page is open, for a browser that keeps nothing. */
const here = new Map<string, string>();
const listeners = new Set<() => void>();
export const subscribe = (listener: () => void) => {
  listeners.add(listener);
  return () => { listeners.delete(listener); };
};

/** The choice, or null: none was made, or what is there is not one of its values. */
export function read<Id extends keyof Kept>(id: Id): KeptValue<Id> | null {
  const { key, values, as } = kept[id];
  let held = here.get(key) ?? null;
  if (held === null) try { held = store(as)?.getItem(key) ?? null; } catch { /* nothing is kept */ }
  return (values as readonly string[]).includes(held ?? '') ? held as KeptValue<Id> : null;
}

/** Null takes the choice back. Another name or value than those above is not written. */
export function write<Id extends KeptId>(id: Id, value: KeptValue<Id> | null): void {
  if (!Object.hasOwn(kept, id) || id as string === 'started') return;
  const { key, values, as } = kept[id];
  if (value !== null && !(values as readonly string[]).includes(value)) return;
  if (value === null) here.delete(key);
  else here.set(key, value);
  try {
    if (value === null) store(as)?.removeItem(key);
    else store(as)?.setItem(key, value);
  } catch { /* it lasts as long as the page */ }
  listeners.forEach((l) => l());
}
