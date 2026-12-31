// The ask the pilot brought forward, and what takes the page from it.
import type { Snapshot } from '../state.ts';
import { live } from '../wire/select.ts';

/** What was there when it was brought forward, and is there now. */
export interface Marks { flight: string | null; amber: boolean; booking: string | null; filing: boolean; off: boolean }
export function marksOf(s: Snapshot): Marks {
  const open = (live.asks(s) ?? []).filter((a) => a.state === 'current' || a.state === 'waiting'), window = (id: string) => open.find((a) => a.id === id)?.window ?? null, filing = window('submitFiling');
  return { flight: live.flightId(s) ?? null, amber: open.some((a) => a.amber), booking: window('makePlan'), filing: filing === 'waiting' || filing === 'stopped', off: !!live.awayUnasked(s) };
}
export const sameMarks = (a: Marks, b: Marks): boolean => a.flight === b.flight && a.amber === b.amber && a.booking === b.booking && a.filing === b.filing && a.off === b.off;

/** It gives way when an ask turns amber, when a booking begins or stops, when the filing needs the pilot, and when the connection ends by itself. The ask it is about stays. */
export function frontNow(front: string | null, was: Marks, now: Marks): string | null {
  if (front === null || was.flight !== now.flight || (now.amber && !was.amber) || (now.off && !was.off)) return null;
  const books = !!now.booking && (!was.booking || (now.booking === 'stopped' && was.booking !== 'stopped'));
  if (books && front !== 'makePlan') return null;
  return now.filing && !was.filing && front !== 'submitFiling' ? null : front;
}

/** Which emergency is on: two on one flight differ in when they began. */
export const emergencyFrom = (s: Snapshot): string | null => live.emergency(s)?.from ?? null;
