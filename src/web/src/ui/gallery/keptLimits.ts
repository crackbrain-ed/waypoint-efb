import kept from '../../../../../design-system/line/scenes/behind.json';
import type { LimitsUnder, SkyColour } from '../shell/SkyGround.tsx';

const shares = kept as Record<string, string>, COLS = 64, ROWS = 40, NONE = 65;
/** A letter for each percent, and behind it how often it comes, if more than once. */
export const packed = (all: readonly number[]) => all.map((share) => String.fromCharCode(NONE + Math.round(100 * share))).join('').replace(/(.)\1+/g, (same, one: string) => one + String(same.length));
const unpacked = (text: string) => Array.from(text.matchAll(/(\D)(\d*)/g), ([, one, many]) => new Array<number>(Number(many || 1)).fill((one.charCodeAt(0) - NONE) / 100)).flat();
export const keyOf = (picture: string, theme: string, tint: SkyColour | null | undefined, sky: Parameters<LimitsUnder>[0]) => [picture, theme, tint?.join() ?? 'plain', sky ? [...sky.colors, sky.ground].map((c) => c.join()).join(' ') : 'flat'].join(' ');
/** What may show of the gallery's own pictures, as the page works it out of their light; a gallery has no light of a picture. scripts/behindWords.mjs writes and holds it: first the one strength for the whole page, then 64 parts across and 40 down for each step of the tone; behind a | the same for where the weather is drawn. */
export const keptLimits = (picture: string, theme: string, tint?: SkyColour | null): LimitsUnder => (sky) => {
  const text = shares[keyOf(picture, theme, tint, sky)];
  if (!text) throw new Error(`No limits are kept for ${keyOf(picture, theme, tint, sky)}: npm run test:behind -- --keep`);
  const [[even, ...all], weather] = text.split('|').map(unpacked);
  return { cols: COLS, rows: ROWS, bands: all.length / COLS / ROWS, side: 5, wide: 320, high: 200, shares: all, least: Math.min(...all), even, ...(weather && { weather: { even, shares: weather.slice(1), least: Math.min(...weather.slice(1)) } }) };
};
