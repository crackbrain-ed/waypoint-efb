// The aircraft's pitch in the drawing: nose up is positive. A table by place along the line, and the sim's own figure held close to it, so
// that a wrong sign or a wild reading never draws a dive in the climb. The climb is gentler than real on purpose.
import { along } from './linePlace.ts';

/** By place along the line, straight between the points. From the top of climb to the top of descent it is one figure. */
const table: readonly (readonly [at: number, degrees: number])[] = [
  [1, 0], [1.25, 8], [2.5, 6], [4.2, 3.5], [4.4, 2.5], [8.2, 2.5], [8.7, -1], [10, -1], [10.8, 3], [11.45, 4.5], [11.6, 0],
];
/** How far the sim's figure may lie from the table's, and what is never passed. */
const NEAR = 3, DOWN = -5, UP = 12;

/** The table's figure for a place. Before the take-off and after the touch-down it is 0. */
export const tablePitch = (at: number): number => along(table, at) ?? 0;

/** `sim` is the sim's own pitch, and null where there is none or it is an old one. */
export function pitchAt(at: number, sim: number | null): number {
  const usual = tablePitch(at);
  if (sim === null || !Number.isFinite(sim)) return usual;
  return Math.min(UP, Math.max(DOWN, Math.min(usual + NEAR, Math.max(usual - NEAR, sim))));
}
