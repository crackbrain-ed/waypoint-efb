import { FEW, NARROW } from './chart.ts';
import { useWidth } from './width.ts';

/** A flight of a line: its value on the scale, or `other`, recorded in another measure. */
interface Recorded { value: number | null; other?: boolean }
export const recorded = (points: readonly Recorded[]) => points.filter((p) => p.value !== null || p.other).length;
/** The last ten, unless there is nothing to compare in them. */
export function fewOf<P extends Recorded>(points: readonly P[]): readonly P[] { const last = points.slice(-FEW); return recorded(last) < 2 ? points : last; }

/** What a `TrendLine` of the last flights shows in the width of the place it stands in, for the words around it: the points, whether they are the last ten, and whether there is a line at all. */
export function useShown<P extends Recorded>(points: readonly P[]): [ReturnType<typeof useWidth<HTMLElement>>[0], { shown: readonly P[]; few: boolean; line: boolean }] {
  const [place, width] = useWidth<HTMLElement>(), line = recorded(points) >= 2, ten = !!width && width < NARROW, shown = ten && line ? fewOf(points) : points;
  return [place, { shown, few: ten && (shown !== points || !line), line }];
}
