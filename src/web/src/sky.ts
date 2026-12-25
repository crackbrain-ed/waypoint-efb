// The colours of the one sky behind every page, by the sun's height in degrees: design-system/line/sky.json, read as
// numbers and mixed. Without a known height, or with a file that is not right, there is no sky: the page then shows the
// flat ground tone of its theme.
import file from '../../../design-system/line/sky.json' with { type: 'json' };
import type { Theme } from './ui/base/theme.ts';

/** Red, green and blue, each a whole number from 0 to 255. */
export type Colour = readonly [number, number, number];
/** What the sky is at one height of the sun: its own colour, and the tone laid over it from the top. */
export interface Sky { sky: Colour; ground: Colour }
interface Stop extends Sky { sun: number }
export type SkyTable = Record<Theme, readonly Stop[]>;
/** The sun's height at the left edge, in the middle and at the right edge of the page. */
export type Heights = readonly [left: number | null, middle: number | null, right: number | null];
export interface PageSky { left: Colour; middle: Colour; right: Colour; tone: Colour }

const within = (n: unknown, from: number, to: number): n is number => typeof n === 'number' && n >= from && n <= to;
const isColour = (c: unknown): c is Colour => Array.isArray(c) && c.length === 3 && c.every((n) => Number.isInteger(n) && within(n, 0, 255));

function stops(list: unknown): Stop[] | null {
  if (!Array.isArray(list) || !list.length) return null;
  const out: Stop[] = [];
  for (const one of list) {
    const { sun, sky, ground } = (one ?? {}) as Record<string, unknown>;
    if (!within(sun, -90, 90) || !isColour(sky) || !isColour(ground) || (out.length && sun <= out[out.length - 1].sun)) return null;
    out.push({ sun, sky, ground });
  }
  return out;
}

/** The two tables of the file. Null as soon as one value is not a number in its range, or the heights don't rise. */
export function readSky(raw: unknown): SkyTable | null {
  const all = (raw ?? {}) as Record<string, unknown>, dark = stops(all.dark), light = stops(all.light);
  return dark && light && { dark, light };
}

const kept = readSky(file);
/** Every sky a theme has a colour for, from the night to the day; those between are mixed of two neighbours. */
export const skiesOf = (theme: Theme): readonly Sky[] => kept?.[theme] ?? [];

/** The sky at one height of the sun, between two stops mixed in a straight line, in whole steps. Null: no sky. */
export function skyAt(theme: Theme, sun: number | null, table: SkyTable | null = kept): Sky | null {
  if (!table || !within(sun, -90, 90)) return null;
  const list = table[theme], next = list.findIndex((stop) => sun < stop.sun);
  if (next === 0) return { sky: list[0].sky, ground: list[0].ground };
  if (next < 0) return { sky: list[list.length - 1].sky, ground: list[list.length - 1].ground };
  const a = list[next - 1], b = list[next], share = (sun - a.sun) / (b.sun - a.sun);
  const mix = (from: Colour, to: Colour): Colour => [0, 1, 2].map((i) => Math.round(from[i] + (to[i] - from[i]) * share)) as unknown as Colour;
  return { sky: mix(a.sky, b.sky), ground: mix(a.ground, b.ground) };
}

/** The three colours across a page and the tone over them, which is the middle's. Null when one height isn't known: no part is guessed. */
export function skyAcross(theme: Theme, heights: Heights, table: SkyTable | null = kept): PageSky | null {
  const [left, middle, right] = heights.map((sun) => skyAt(theme, sun, table));
  return left && middle && right && { left: left.sky, middle: middle.sky, right: right.sky, tone: middle.ground };
}
