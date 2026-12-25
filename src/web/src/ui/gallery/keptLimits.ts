import kept from '../../../../../design-system/line/scenes/behind.json';
import type { LimitsUnder, SkyColour } from '../shell/SkyGround.tsx';

const shares = kept as Record<string, string>, COLS = 16, ROWS = 10;
export const keyOf = (picture: string, theme: string, tint: SkyColour | null | undefined, sky: Parameters<LimitsUnder>[0]) => [picture, theme, tint?.join() ?? 'plain', sky ? [...sky.colors, sky.ground].map((c) => c.join()).join(' ') : 'flat'].join(' ');
/** What may show of the gallery's own pictures, as the page works it out of their light; a gallery has no light of a picture. scripts/behindWords.mjs writes and holds it: a letter for each percent, first of the one strength for the whole page, then of 16 parts across and 10 down for each step of the tone. */
export const keptLimits = (picture: string, theme: string, tint?: SkyColour | null): LimitsUnder => (sky) => {
  const text = shares[keyOf(picture, theme, tint, sky)];
  if (!text) throw new Error(`No limits are kept for ${keyOf(picture, theme, tint, sky)}: npm run test:behind -- --keep`);
  const [even, ...all] = Array.from(text, (c) => (c.charCodeAt(0) - 48) / 100);
  return { cols: COLS, rows: ROWS, bands: all.length / COLS / ROWS, side: 20, wide: 320, high: 200, shares: all, least: Math.min(...all), even };
};
