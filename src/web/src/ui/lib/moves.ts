// What may move beside the sim: the weather only while the window is shown and in front, and every movement only as far as the ladder of
// lineClock.ts lets it.
import { useRef, useSyncExternalStore } from 'react';
import { isFront, ladder, onFront, type Moving } from '../line/lineClock.ts';

/** Whether the ladder has made this stand. */
export const useStands = (what: Moving): boolean => useSyncExternalStore(ladder.onStep, () => ladder.stands(what));
/** How many steps down the ladder is. */
export const useStep = (): number => useSyncExternalStore(ladder.onStep, ladder.step);

const onWeather = (changed: () => void) => { const ends = [onFront(changed), ladder.onStep(changed)]; return () => ends.forEach((end) => end()); };
/** Whether the weather moves now. */
export function useWeather(still: boolean): boolean {
  const runs = useSyncExternalStore(onWeather, () => isFront() && !ladder.stands('weather'));
  return runs && !still;
}

/** The marks of a part of the weather. One that has moved is held where it is, so nothing jumps when the window goes behind another; one that never moved is the whole still picture. `of`: another picture begins anew. */
export function useMove(move: boolean, of = ''): { 'data-move'?: 'on'; 'data-held'?: true } {
  const was = useRef({ of, moved: false });
  if (was.current.of !== of) was.current = { of, moved: false };
  if (move) was.current.moved = true;
  return was.current.moved ? { 'data-move': 'on', ...(!move && { 'data-held': true }) } : {};
}
