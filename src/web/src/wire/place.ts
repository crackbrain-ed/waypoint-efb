// Where the page runs, and what may be pressed there. The core refuses a device by itself; the page does not draw what would be refused.
import type { LockState } from '../answer.ts';
import { lock as read } from './select.ts';
import { presses, type PressId } from './presses/index.ts';

export type Place = 'pc' | 'device';

/** Only the core's own word makes it the PC. Before that word, or with another, it is a device. */
export const placeOf = (lock: LockState | null | undefined): Place => (lock && read.here(lock) === 'pc' ? 'pc' : 'device');

export const may = (press: PressId, place: Place): boolean => presses[press].who === 'all' || place === 'pc';
