// Where a city stands in the foot of the page: its landmark on its airport's axis, and never in the free middle.
import table from '../../../../../design-system/line/landmarks.json' with { type: 'json' };

/** Every drawing is so large, in its own units. */
export const DRAWING = { width: 400, height: 120 };
const points = table as unknown as Record<string, { x: number; y: number } | undefined>;
/** The landmark of a drawing, from its left. One without an entry has its middle. */
export const landmarkOf = (id: string) => (Object.hasOwn(points, id) && points[id]?.x) || DRAWING.width / 2;

export interface Room {
  /** The page without the places at its left. */
  width: number;
  height: number;
  /** From the page's edge to the airport's axis. */
  axis: number;
}
/** Under this width one airport is shown, and under the next one the distance stands over the weather and not between the cities. */
const ONE = 600, OVER = 813, DOTS = 1073;
/** The free middle: distance and time with room at both sides. */
export const middleOf = (width: number) => (width < OVER ? 20 : width < DOTS ? 150 : 250);

/** How much a drawing is made larger. It ends before the free middle, under the top of its room, and at its limit. */
export function cityScale({ width, height, axis }: Room, side: 'left' | 'right', landmark: number, maxScale: number): number {
  const inward = side === 'left' ? DRAWING.width - landmark : landmark;
  const free = width < ONE ? Math.min((width - axis) / inward, width / DRAWING.width) : (width / 2 - middleOf(width) / 2 - axis) / inward;
  return Math.max(0, Math.floor(Math.min(maxScale, free, (height - 8) / DRAWING.height) * 1000) / 1000);
}
