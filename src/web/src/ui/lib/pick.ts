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

/** Where one of the things of a drawing stands, in pixels. Two with the same `place` have equal values; without it, or with another, they are only drawn on one spot. */
export interface Spot { id: string; x: number; y: number; place?: string }
/** Closer together than this no finger and no eye tells two apart: they lie on one place. */
const ONE_PLACE = 1;
/** All that lie on the place of this one, itself too, in their order. Those that touch in a chain are one group, so it is the same from each of them. */
export function onPlaceOf(all: readonly Spot[], id: string | undefined): readonly Spot[] {
  const found = new Set(all.filter((one) => one.id === id));
  for (const from of found) for (const one of all) if (Math.hypot(one.x - from.x, one.y - from.y) < ONE_PLACE) found.add(one);
  return all.filter((one) => found.has(one));
}
/** Whether all of them have equal values. */
export const isOnePlace = (all: readonly Spot[]) => all.every((one) => one.place !== undefined && one.place === all[0].place);
/** What lies nearest to a place of a drawing, and how far off it is. Of several on one place it is the chosen one, else the latest, which is drawn over the others. */
export function nearestOf(all: readonly Spot[], { x, y }: { x: number; y: number }, chosen?: string): { id: string; far: number } | undefined {
  let found: { id: string; far: number } | undefined;
  for (const one of all) { const far = Math.hypot(one.x - x, one.y - y); if (!found || far <= found.far) found = { id: one.id, far }; }
  return found && onPlaceOf(all, found.id).some((one) => one.id === chosen) ? { id: chosen!, far: found.far } : found;
}
/** A further tap on several that lie on one place: from the latest to the oldest, and round again. */
export function underneath(all: readonly Spot[], id: string): string {
  const here = onPlaceOf(all, id), at = here.findIndex((one) => one.id === id);
  return (here[at - 1] ?? here.at(-1) ?? { id }).id;
}

const WAYS: Record<string, number> = { ArrowLeft: -1, ArrowRight: 1, Home: -Infinity, End: Infinity };
const UPRIGHT: Record<string, number> = { ...WAYS, ArrowDown: -1, ArrowUp: 1 };
/** How many points a key goes along a chart: one with an arrow, all the way with Home and End; null for another key. With `upright` the arrows up and down go too. */
export function wayOf(e: KeyboardEvent, upright = false): number | null {
  const ways = upright ? UPRIGHT : WAYS, way = Object.hasOwn(ways, e.key) ? ways[e.key] : null;
  if (way !== null) e.preventDefault();
  return way;
}
