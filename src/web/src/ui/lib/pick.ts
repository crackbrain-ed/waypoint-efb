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

const WAYS: Record<string, number> = { ArrowLeft: -1, ArrowRight: 1, Home: -Infinity, End: Infinity };
/** How many points a key goes along a chart: one with an arrow, all the way with Home and End; null for another key. */
export function wayOf(e: KeyboardEvent): number | null {
  const way = Object.hasOwn(WAYS, e.key) ? WAYS[e.key] : null;
  if (way !== null) e.preventDefault();
  return way;
}
