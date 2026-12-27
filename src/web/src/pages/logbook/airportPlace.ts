import type { Insights } from '../../state.ts';

/** Where the pilot was in the lists, while an airport is open: Back comes to the same place. It goes with the flights it was made for. */
export interface Place {
  picked: string | null; airports: boolean; routes: boolean;
  /** The airport that Back was pressed on, until the list has it. */
  back: string | null;
  /** It was opened by its stamp among the newest places. */
  stamp: boolean;
}
const places = new WeakMap<Insights, Place>();
export function placeOf(view: Insights): Place {
  let place = places.get(view);
  if (!place) places.set(view, place = { picked: null, airports: false, routes: false, back: null, stamp: false });
  return place;
}
