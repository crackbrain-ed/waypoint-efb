// What may move beside the sim: the weather only while the window is shown and in front, and every movement only as far as the ladder of
// lineClock.ts lets it.
import { useEffect, useState, useSyncExternalStore, type RefObject } from 'react';
import { isFront, isStill, ladder, onFront, type Moving } from '../line/lineClock.ts';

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

/** Whether something lies on the screen. Before that is known it does not; without a way to ask it does. */
function useOnScreen(place: RefObject<Element | null>): boolean {
  const [seen, setSeen] = useState(typeof IntersectionObserver === 'undefined');
  useEffect(() => {
    if (typeof IntersectionObserver === 'undefined') return;
    const watch = new IntersectionObserver((found) => setSeen(found.at(-1)!.isIntersecting)), one = place.current!;
    watch.observe((one as Partial<SVGElement>).ownerSVGElement ?? one);
    return () => watch.disconnect();
  }, [place]);
  return seen;
}
/** Whether a drawing that is made once moves now: as the weather, and only while it is on the screen. */
export function useMoves(place: RefObject<Element | null>): boolean {
  if (__TABLET__) return false;
  const seen = useOnScreen(place), runs = useSyncExternalStore(onWeather, () => isFront() && !isStill() && !ladder.stands('weather'));
  return seen && runs;
}
