// What may move beside the sim: the weather only while the window is shown and in front, and every movement only as far as the ladder of
// lineClock.ts lets it.
import { useSyncExternalStore } from 'react';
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
