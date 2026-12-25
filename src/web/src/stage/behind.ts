// What is behind the page: the sky alone, or a picture with the sky over it. How far a picture may show through is worked out here from its
// own light, so that every word on the page can be read on it, in both themes and at every time of day.
import type { SetupView, Snapshot, WallpaperTint } from '../state.ts';
import { skiesOf } from '../sky.ts';
import { live, setup } from '../wire/select.ts';

export type Theme = 'dark' | 'light';
export type Colour = readonly [number, number, number];
/** The sky of now: at the left edge, in the middle and at the right edge, and the tone over it. */
export interface SkyNow { colors: readonly [Colour, Colour, Colour]; ground: Colour }
/** The darkest and the lightest points of a picture, each as one colour (wire/pictureLight.ts). */
export type Ends = readonly Colour[];

/** The core keeps how strong the sky lies over the picture, 0 to 90. The page says how much of the picture shows through: what is left of 100. */
export const LEAST_SHOWN = 10, MOST_SHOWN = 60;
/** The flat ground of a theme and the colours of its words, as in the colour tokens of Line (behind.test.ts holds them to it). */
export const GROUND: Record<Theme, Colour> = { dark: [11, 13, 16], light: [243, 245, 248] };
export const PANEL: Record<Theme, Colour> = { dark: [23, 27, 33], light: [255, 255, 255] };
export const WORDS: Record<Theme, Record<string, Colour>> = {
  dark: { text: [241, 244, 248], muted: [163, 172, 184], accent: [140, 203, 255], caution: [240, 180, 90], danger: [255, 147, 133], ok: [127, 217, 154] },
  light: { text: [17, 22, 28], muted: [56, 65, 75], accent: [10, 87, 156], caution: [122, 67, 0], danger: [168, 31, 23], ok: [18, 97, 58] },
};
/** How strong the line ahead is drawn over a picture. In Light it is a little stronger than over the sky alone, where it has just the 3 to 1 a line needs. */
export const LINE_AHEAD: Record<Theme, number> = { dark: 0.7, light: 0.8 };
/** The rings and dots of the line. They are no words: 3 to 1. */
export const EDGE: Record<Theme, Colour> = { dark: [132, 143, 156], light: [108, 118, 131] };
/** Where the weather is drawn in Dark, a picture shows only as much as a ring of this colour allows: on a lighter ground clouds and a bolt would be lost, and words on them don't let them be lighter. In Light the rings themselves hold it. A little darker than the rings once were: with their colour one cloud was already lost. */
export const WEATHER_RING: Colour = [121, 132, 145];
/** The accents over a picture: the page of today's own. The theme's is none: the sky as it is. */
export const TINTS: Record<Exclude<WallpaperTint, 'theme'>, Record<Theme, Colour>> = {
  blue: { dark: [18, 49, 92], light: [214, 228, 247] }, green: { dark: [18, 63, 58], light: [211, 235, 228] },
  amber: { dark: [74, 42, 18], light: [246, 227, 205] }, violet: { dark: [59, 31, 77], light: [231, 217, 241] },
};
export const tintOf = (tint: WallpaperTint | undefined, theme: Theme): Colour | null => (tint && tint !== 'theme' ? TINTS[tint]?.[theme] ?? null : null);
/** How much of the sky's colour an accent takes: SkyGround's own share. */
export const TINT_SHARE = 0.35;

const mix = (from: Colour, to: Colour, share: number): Colour => [0, 1, 2].map((i) => from[i] + (to[i] - from[i]) * share) as unknown as Colour;
export const light = (c: Colour): number => { const [r, g, b] = c.map((v) => ((v /= 255) <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4)); return 0.2126 * r + 0.7152 * g + 0.0722 * b; };
export function contrast(a: Colour, b: Colour): number {
  const x = light(a), y = light(b);
  return (Math.max(x, y) + 0.05) / (Math.min(x, y) + 0.05);
}
/** What a word needs to what is behind it: 4.5 to 1, and a little for the whole steps a screen draws in. */
const LEAST = 4.55, LEAST_SIGN = 3.05;
const signsRead = (theme: Theme, ground: Colour, ring: Colour) => contrast(ring, ground) >= LEAST_SIGN && contrast(mix(ground, WORDS[theme].accent, LINE_AHEAD[theme]), ground) >= LEAST_SIGN;

/** The veils that are hardest to read on. A word of the dark theme is lighter than its ground, so only a veil that no other one is lighter than in every colour counts; in the light theme the other way round. */
const kept = new Map<string, readonly Colour[]>();
function hardest(theme: Theme, tint: Colour | null): readonly Colour[] {
  const key = `${theme} ${tint?.join() ?? ''}`, had = kept.get(key);
  if (had) return had;
  const over = (c: Colour) => (tint ? mix(c, tint, TINT_SHARE) : c), stops = skiesOf(theme), all: Colour[] = [over(GROUND[theme])];
  for (const here of stops.flatMap((a, i) => (stops[i + 1] ? [0, 0.25, 0.5, 0.75].map((s) => mix(a.sky, stops[i + 1].sky, s)) : [a.sky])))
    for (const tone of stops) for (const share of [0, 0.38, 0.82, 1]) all.push(mix(over(here), over(tone.ground), share));
  const worse = (a: Colour, b: Colour) => a.every((v, i) => (theme === 'dark' ? v >= b[i] : v <= b[i]));
  const left = all.reduce<Colour[]>((edge, c) => (edge.some((e) => worse(e, c)) ? edge : [...edge.filter((e) => !worse(c, e)), c]), []);
  kept.set(key, left);
  return left;
}

/** The highest share of a picture, 0 to 60, at which every word can still be read on it. While its light is not known it is taken for the worst there is: white in Dark, black in Light. */
export function showLimit(ends: Ends | null, theme: Theme, tint: Colour | null = null, veils = hardest(theme, tint), ring: Colour | null = null): number {
  const parts: Ends = ends ?? [theme === 'dark' ? [255, 255, 255] : [0, 0, 0]], words = Object.values(WORDS[theme]);
  const read = (share: number) => parts.every((part) => veils.every((veil) => { const ground = mix(veil, part, share / 100); return words.every((word) => contrast(word, ground) >= LEAST) && (!ring || signsRead(theme, ground, ring)); }));
  let share = 0;
  // Halved each time: more of a picture that is hard to read on is never easier.
  for (let step = 32; step; step >>= 1) if (share + step <= MOST_SHOWN && read(share + step)) share += step;
  return share;
}

/** The parts of a picture as far as they are needed here (wire/pictureLight.ts). */
interface PartsOf { cols: number; rows: number; side: number; wide: number; high: number; least: ArrayLike<number>; most: ArrayLike<number> }
/** Colours this near to one another are taken for one, the one that is harder to read on. */
const ALIKE = 8;
/** In so many steps the tone over the sky is looked at, from none at the foot of the page to whole at its top. */
const BANDS = 8;
/** The sky of now as it lies over a picture, in each step of its tone. Without one the flat ground. */
function veilsOf(sky: SkyNow | null, theme: Theme, tint: Colour | null): readonly (readonly Colour[])[] {
  const over = (c: Colour) => (tint ? mix(c, tint, TINT_SHARE) : c);
  return sky ? Array.from({ length: BANDS }, (_, i) => sky.colors.flatMap((c) => [i, i + 1].map((n) => mix(over(c), over(sky.ground), n / BANDS)))) : [[over(GROUND[theme])]];
}
/** How much of each part of a picture may show behind words and signs under this sky, and how much everywhere, each 0 to 0.6. `even` is what one strength for the whole page would be, under every sky there can be. */
export function limitsOf({ least, most, ...rest }: PartsOf, ends: Ends | null, theme: Theme, tint: Colour | null = null, sky: SkyNow | null = null) {
  const bands = veilsOf(sky, theme, tint), hard = theme === 'dark' ? most : least, to = (v: number) => (theme === 'dark' ? Math.min(255, Math.ceil(v / ALIKE) * ALIKE) : Math.floor(v / ALIKE) * ALIKE);
  const even = showLimit(ends, theme, tint) / 100, under = (ring: Colour) => ({ even, least: showLimit(ends, theme, tint, bands.flat(), ring) / 100, shares: bands.flatMap((veils) => { const had = new Map<number, number>(); return Array.from({ length: rest.cols * rest.rows }, (_, i) => {
    const colour = [0, 1, 2].map((c) => to(hard[i * 3 + c])) as unknown as Colour, key = colour[0] * 65536 + colour[1] * 256 + colour[2];
    let share = had.get(key);
    if (share === undefined) had.set(key, share = showLimit([colour], theme, tint, veils, ring) / 100);
    return share;
  }); }) });
  return { ...rest, bands: bands.length, ...under(EDGE[theme]), ...(theme === 'dark' && { weather: under(WEATHER_RING) }) };
}

/** What is drawn of a saved strength. One that shows more than the words allow is drawn at the limit; what is saved stays. */
export const shownOf = (strength: number, limit: number): number => Math.min(limit, Math.max(LEAST_SHOWN, 100 - strength));
export const strengthOf = (shown: number): number => 100 - shown;

/** The picture behind the page now, as the core says it. None in flight where only the sky is wanted, and none where the sky is chosen. */
export interface Behind { shown: NonNullable<Snapshot['wallpaper']>; solid: number }
export function behindOf(s: Snapshot): Behind | null {
  const shown = live.wallpaper(s);
  return shown ? { shown, solid: live.boxes(s) ?? 100 } : null;
}
/** A picture is chosen and only the sky is drawn: the flight is between off blocks and on blocks. */
export const plainNow = (s: Snapshot, view: SetupView): boolean => setup.picture(view) !== null && setup.plainInFlight(view) && !live.wallpaper(s);
