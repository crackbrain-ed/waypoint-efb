import { useLayoutEffect, useRef, useState, type CSSProperties } from 'react';
import { canFade, fadeOf, marksOf, pointsOf, sameMarks, type Colour, type Marks } from '../lib/fade.ts';
import { ownPicture } from '../lib/ownPicture.ts';
import { usePhone } from '../lib/phone.ts';
import { watchWords, wordsIn } from '../lib/words.ts';

/** Red, green and blue, each a whole number from 0 to 255. */
export type SkyColour = readonly [number, number, number];

export interface SkyGroundProps {
  /** The sky at the left edge, in the middle and at the right edge, mixed already. A phone shows only the middle. */
  colors?: readonly [SkyColour, SkyColour, SkyColour] | null;
  /** The tone laid over it from the top. */
  ground?: SkyColour | null;
  /** The picture under the sky: an address of wayPoint's own, or a picture the page holds. */
  picture?: string | null;
  /** How strong the sky lies over the picture where the page is empty, 0 to 1: the picture's share is what is left of it. Without a picture it is always whole. */
  veil?: number;
  /** How strong it lies behind all there is to read, as strong as `veil` or stronger. A browser that can't fade the picture there has it on the whole page. */
  words?: number;
  /** A colour mixed into the sky over a picture. */
  tint?: SkyColour | null;
}

/** How much of the sky's colour the tint takes. */
const TINT = 0.35;
const isColour = (c: unknown): c is SkyColour => Array.isArray(c) && c.length === 3 && c.every((n) => Number.isInteger(n) && n >= 0 && n <= 255);

const shareOf = (veil: number) => (Number.isFinite(veil) ? Math.min(1, Math.max(0, veil)) : 1);

/**
 * What is left of the picture behind the words. It lies between the picture and the sky, in the sky's own colours, so there is no edge and no other tone.
 * It is a small drawing the browser draws large and soft, made again only when the words stand elsewhere or the sky is another.
 */
function Fade({ sky, tone, most, onFail }: { sky: readonly Colour[] | null; tone: Colour | null; most: number; onFail: () => void }) {
  // On a phone the sky has one colour across, as in its style.
  const phone = usePhone(), at = useRef<HTMLCanvasElement>(null), seen = useRef<{ marks: Marks; fade: Float32Array } | null>(null), draw = useRef(() => {});
  draw.current = () => {
    const canvas = at.current!, { marks, fade } = seen.current ?? {};
    if (!marks || !fade) return;
    // Drawn by the PC and not by its graphics card: it is small, and a card that starts anew would lose it.
    const pen = canvas.getContext('2d', { willReadFrequently: true });
    if (!pen) return onFail();
    const flat = (getComputedStyle(canvas.parentElement!).backgroundColor.match(/[\d.]+/g) ?? [0, 0, 0]).slice(0, 3).map(Number);
    const over = sky && tone ? { across: phone ? [sky[1]] : sky, tone } : { across: [flat], tone: flat };
    if (canvas.width !== marks.cols || canvas.height !== marks.rows) [canvas.width, canvas.height] = [marks.cols, marks.rows];
    const points = pen.createImageData(marks.cols, marks.rows);
    points.data.set(pointsOf(fade, marks, over, most));
    pen.putImageData(points, 0, 0);
  };
  useLayoutEffect(() => {
    const ground = at.current!.parentElement!, page = ground.parentElement!;
    return watchWords(page, ground, () => {
      const { width, height, left, top } = ground.getBoundingClientRect();
      if (!width || !height) return;
      const marks = marksOf(wordsIn(page, ground).map((a) => ({ left: a.left - left, top: a.top - top, right: a.right - left, bottom: a.bottom - top })), width, height);
      if (sameMarks(seen.current?.marks ?? null, marks)) return;
      seen.current = { marks, fade: fadeOf(marks) };
      draw.current();
    });
  }, []);
  useLayoutEffect(() => draw.current(), [sky?.join(), tone?.join(), most, phone]);
  return <canvas ref={at} className="wl-sky-ground__fade" />;
}

/**
 * The one sky behind the whole page. Without three whole colours and their tone it is the flat ground of the theme: no
 * part is guessed. React writes a colour only when it is another one, so a new reading with the same sky paints nothing.
 */
export function SkyGround({ colors, ground, picture, veil = 1, words = veil, tint }: SkyGroundProps) {
  const [failed, setFailed] = useState<string | null>(null), [whole, setWhole] = useState(false);
  const shown = ownPicture(picture) && picture !== failed ? picture : null;
  const sky = Array.isArray(colors) && colors.length === 3 && colors.every(isColour) && isColour(ground) ? colors as readonly SkyColour[] : null;
  const over = shown && isColour(tint) ? tint : null;
  const mixed = (c: SkyColour) => (over ? c.map((v, i) => Math.round(v + (over[i] - v) * TINT)) : c);
  const empty = shareOf(veil), behind = Math.max(empty, shareOf(words)), fades = shown !== null && behind > empty && !whole && canFade();
  // With commas: a tablet's browser of 2017 reads no other way to write a colour, and no build step changes what a script writes.
  const style: Record<string, string | number> = {};
  if (shown) style['--wl-sky-ground-veil'] = fades ? empty : behind;
  if (sky) {
    ['left', 'middle', 'right'].forEach((side, i) => { style[`--wl-sky-ground-${side}`] = `rgb(${mixed(sky[i]).join(', ')})`; });
    const tone = mixed(ground!);
    style['--wl-sky-ground-tone'] = `rgb(${tone.join(', ')})`;
    for (const share of [82, 38, 0]) style[`--wl-sky-ground-tone-${share}`] = `rgba(${[...tone, share / 100].join(', ')})`;
  }
  return (
    <div className="wl-sky-ground" data-sky={sky ? undefined : 'none'} style={style as CSSProperties} aria-hidden="true">
      {shown && <img className="wl-sky-ground__picture" src={shown} alt="" onError={() => setFailed(shown)} />}
      {!__TABLET__ && fades && <Fade sky={sky && sky.map(mixed)} tone={sky && mixed(ground!)} most={1 - (1 - behind) / (1 - empty)} onFail={() => setWhole(true)} />}
      <div className="wl-sky-ground__veil">
        <div className="wl-sky-ground__sky" />
        <div className="wl-sky-ground__top" />
      </div>
    </div>
  );
}
