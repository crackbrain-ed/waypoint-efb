import type { KeyboardEvent, MouseEvent, PointerEvent } from 'react';

/** Where along a chart the pointer is, in percent of its width; null before there is any layout to measure against. */
export function alongAt(e: MouseEvent<HTMLElement> | PointerEvent<HTMLElement>): number | null {
  const box = e.currentTarget.getBoundingClientRect();
  return box.width > 0 ? ((e.clientX - box.left) / box.width) * 100 : null;
}
/** Where in a drawing the pointer is, in pixels, and how large the drawing is. */
export function spotAt(e: MouseEvent<HTMLElement> | PointerEvent<HTMLElement>): { x: number; y: number; width: number; height: number } {
  const { left, top, width, height } = e.currentTarget.getBoundingClientRect();
  return { x: e.clientX - left, y: e.clientY - top, width, height };
}

/** What lies nearest to a place of a drawing, and how far off it is in pixels. Of two on one place it is the later one, which is drawn over the other. */
export function nearestOf(all: readonly { id: string; x: number; y: number }[], { x, y }: { x: number; y: number }): { id: string; far: number } | undefined {
  let found: { id: string; far: number } | undefined;
  for (const one of all) { const far = Math.hypot(one.x - x, one.y - y); if (!found || far <= found.far) found = { id: one.id, far }; }
  return found;
}

const WAYS: Record<string, number> = { ArrowLeft: -1, ArrowRight: 1, Home: -Infinity, End: Infinity };
const UPRIGHT: Record<string, number> = { ...WAYS, ArrowDown: -1, ArrowUp: 1 };
/** How many points a key goes along a chart: one with an arrow, all the way with Home and End; null for another key. With `upright` the arrows up and down go too. */
export function wayOf(e: KeyboardEvent, upright = false): number | null {
  const ways = upright ? UPRIGHT : WAYS, way = Object.hasOwn(ways, e.key) ? ways[e.key] : null;
  if (way !== null) e.preventDefault();
  return way;
}
