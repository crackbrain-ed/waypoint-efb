// A change of the flight as one move: the aircraft, the filled line, the part of the line in the picture, the stops and the words over the line
// go by the one curve and the one clock here. Whatever moves asks `move` for it and draws its own path.
import type { LineClock } from './lineClock.ts';

/** Which flight the page is at, and where in it. None while the aircraft can't be placed: then nothing moves. */
export interface Moment { flight: string; stage: string }
export const turns = (was: Moment | null | undefined, now: Moment | null | undefined): boolean => !!was && !!now && was.flight === now.flight && was.stage !== now.stage;

/** As --wl-motion-long: what moves by itself. */
export const GLIDE = 420;
/** In milliseconds: from one stage to the next, a correction backwards, and from one reading to the one after it. */
export const MOVE = 1200, BACK = 200, STEADY = 1000;
/** Out to the whole flight, once it is over. */
export const WIDE = 2400;
/** The old words are gone, the stop behind is filled, the new words are there. */
const OUT = 350, FILLED = 650, IN = 1000;

const part = (from: number, to: number, ms: number) => Math.min(1, Math.max(0, (ms - from) / (to - from)));
/** How much there is of the old words, of the new ones and of the new look of a stop, so long after the move began. */
export const wordsAt = (ms: number) => ({ out: 1 - part(0, OUT, ms), in: part(OUT, IN, ms), fills: part(OUT, FILLED, ms) });

/** `ms`: how long it takes. `even`: at one pace, and `soft` at both ends. Without either it is quick at first and then soft. */
export interface Pace { ms: number; even?: boolean; soft?: boolean }
/** Draws a path from 0 to 1, with the milliseconds gone. It ends with exactly 1; the answer stops it where it is. */
export const move = (clock: LineClock, path: (along: number, ms: number) => void, { ms, even, soft }: Pace = { ms: MOVE }): (() => void) =>
  clock.run((way) => path(even || way >= 1 ? way : soft ? way * way * (3 - 2 * way) : 1 - (1 - way) ** 3, way * ms), ms);

/** What a page leaves to the one that takes its place in the same drawing. It is gone right after: a page that opens later finds nothing. */
export function leaving<T>() {
  let left: T | null = null;
  return { leave(what: T) { left = what; queueMicrotask(() => { if (left === what) left = null; }); }, found: () => left };
}
