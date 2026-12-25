import { useState, type CSSProperties } from 'react';
import { ownPicture } from '../lib/ownPicture.ts';

/** Red, green and blue, each a whole number from 0 to 255. */
export type SkyColour = readonly [number, number, number];

export interface SkyGroundProps {
  /** The sky at the left edge, in the middle and at the right edge, mixed already. A phone shows only the middle. */
  colors?: readonly [SkyColour, SkyColour, SkyColour] | null;
  /** The tone laid over it from the top. */
  ground?: SkyColour | null;
  /** The picture under the sky: an address of wayPoint's own, or a picture the page holds. */
  picture?: string | null;
  /** How strong the sky lies over the picture, 0 to 1: the picture's share is what is left of it, everywhere on the page. Without a picture it is always whole. */
  veil?: number;
  /** A colour mixed into the sky over a picture. */
  tint?: SkyColour | null;
}

/** How much of the sky's colour the tint takes. */
export const TINT = 0.35;
const isColour = (c: unknown): c is SkyColour => Array.isArray(c) && c.length === 3 && c.every((n) => Number.isInteger(n) && n >= 0 && n <= 255);

/**
 * The one sky behind the whole page. Without three whole colours and their tone it is the flat ground of the theme: no
 * part is guessed. React writes a colour only when it is another one, so a new reading with the same sky paints nothing.
 */
export function SkyGround({ colors, ground, picture, veil = 1, tint }: SkyGroundProps) {
  const [failed, setFailed] = useState<string | null>(null);
  const shown = ownPicture(picture) && picture !== failed ? picture : null;
  const sky = Array.isArray(colors) && colors.length === 3 && colors.every(isColour) && isColour(ground) ? colors as readonly SkyColour[] : null;
  const over = shown && isColour(tint) ? tint : null;
  const mixed = (c: SkyColour) => (over ? c.map((v, i) => Math.round(v + (over[i] - v) * TINT)) : c);
  // With commas: a tablet's browser of 2017 reads no other way to write a colour, and no build step changes what a script writes.
  const style: Record<string, string | number> = {};
  if (shown) style['--wl-sky-ground-veil'] = Number.isFinite(veil) ? Math.min(1, Math.max(0, veil)) : 1;
  if (sky) {
    ['left', 'middle', 'right'].forEach((side, i) => { style[`--wl-sky-ground-${side}`] = `rgb(${mixed(sky[i]).join(', ')})`; });
    const tone = mixed(ground!);
    style['--wl-sky-ground-tone'] = `rgb(${tone.join(', ')})`;
    for (const share of [82, 38, 0]) style[`--wl-sky-ground-tone-${share}`] = `rgba(${[...tone, share / 100].join(', ')})`;
  }
  return (
    <div className="wl-sky-ground" data-sky={sky ? undefined : 'none'} style={style as CSSProperties} aria-hidden="true">
      {shown && <img className="wl-sky-ground__picture" src={shown} alt="" onError={() => setFailed(shown)} />}
      <div className="wl-sky-ground__veil">
        <div className="wl-sky-ground__sky" />
        <div className="wl-sky-ground__top" />
      </div>
    </div>
  );
}
