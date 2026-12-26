// In still mode the page draws only when something shown changes. The aircraft moves with every reading, mostly by less than a pixel: what was
// drawn stays until it is a whole one, or until anything else is another.
import { useRef } from 'react';

/** What may differ a little without being seen: places along the line, by `place`, and these by so much. */
const PLACES = ['at', 'from', 'to'], LITTLE: Record<string, number> = { pitch: 0.5, kt: 0.5 };
/** Whether the two look the same. A place may differ by less than `place`; functions are not looked at. */
export function alike(a: unknown, b: unknown, place: number, key = ''): boolean {
  if (Object.is(a, b) || (typeof a === 'function' && typeof b === 'function')) return true;
  if (typeof a === 'number' && typeof b === 'number') return Math.abs(a - b) < (PLACES.includes(key) ? place : LITTLE[key] ?? 0);
  if (typeof a !== 'object' || typeof b !== 'object' || !a || !b) return false;
  const [mine, other] = [Object.keys(a), Object.keys(b)];
  return mine.length === other.length && mine.every((k) => k in b && alike((a as Record<string, unknown>)[k], (b as Record<string, unknown>)[k], place, k));
}
/** What was drawn, while the new one looks the same. `place` 0: always the new one. With another `beat` it is the new one too, so that two drawings of one picture change together. */
export function useQuiet<T>(now: T, place: number, beat?: number): T {
  const kept = useRef({ of: now, beat });
  if (!(place > 0) || kept.current.beat !== beat || !alike(kept.current.of, now, place)) kept.current = { of: now, beat };
  return kept.current.of;
}
