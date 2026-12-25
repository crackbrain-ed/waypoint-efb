import { useLayoutEffect, useMemo, useRef, useState, type CSSProperties } from 'react';
import { canFade, pointsOf, sharesOf, type Colour, type Limits } from '../lib/fade.ts';
import { ownPicture } from '../lib/ownPicture.ts';
import { usePhone } from '../lib/phone.ts';
import { onWeather, weatherBoxes } from '../lib/weatherAt.ts';

/** Red, green and blue, each a whole number from 0 to 255. */
export type SkyColour = readonly [number, number, number];

/** A sky as it is given, without the tint. */
export type LimitsUnder = (sky: { colors: readonly [SkyColour, SkyColour, SkyColour]; ground: SkyColour } | null) => Limits;

export interface SkyGroundProps {
  /** The sky at the left edge, in the middle and at the right edge, mixed already. A phone shows only the middle. */
  colors?: readonly [SkyColour, SkyColour, SkyColour] | null;
  /** The tone laid over it from the top. */
  ground?: SkyColour | null;
  /** The picture under the sky: an address of wayPoint's own, or a picture the page holds. */
  picture?: string | null;
  /** How strong the sky lies over the picture where it is clearest, 0 to 1: the picture's share is what is left of it. Without a picture it is always whole. */
  veil?: number;
  /** How strong it lies on the whole page where the picture is not faded: without `limits`, or in a browser that can't. */
  words?: number;
  /** How much of each part of the picture may show behind words under this sky; null is the flat ground. With it the picture shows what the veil leaves wherever words allow that, and less elsewhere. */
  limits?: LimitsUnder | null;
  /** A colour mixed into the sky over a picture. */
  tint?: SkyColour | null;
}

/** How much of the sky's colour the tint takes. */
const TINT = 0.35;
const isColour = (c: unknown): c is SkyColour => Array.isArray(c) && c.length === 3 && c.every((n) => Number.isInteger(n) && n >= 0 && n <= 255);

const shareOf = (veil: number) => (Number.isFinite(veil) ? Math.min(1, Math.max(0, veil)) : 1);

/**
 * What is taken away of the picture. It lies between the picture and the sky, in the sky's own colours, so there is no edge and no other tone.
 * It is a small drawing the browser draws large and soft, made again only when the page is another size, or the sky, the picture or its strength is another.
 */
function Fade({ sky, tone, limits, share, onFail }: { sky: readonly Colour[] | null; tone: Colour | null; limits: Limits; share: number; onFail: () => void }) {
  // On a phone the sky has one colour across, as in its style.
  const phone = usePhone(), at = useRef<HTMLCanvasElement>(null), seen = useRef<[width: number, height: number] | null>(null), draw = useRef(() => {}), weather = useRef('');
  draw.current = () => {
    const canvas = at.current!;
    if (!seen.current) return;
    // Drawn by the PC and not by its graphics card: it is small, and a card that starts anew would lose it.
    const pen = canvas.getContext('2d', { willReadFrequently: true });
    if (!pen) return onFail();
    const flat = (getComputedStyle(canvas.parentElement!).backgroundColor.match(/[\d.]+/g) ?? [0, 0, 0]).slice(0, 3).map(Number);
    const over = sky && tone ? { across: phone ? [sky[1]] : sky, tone } : { across: [flat], tone: flat };
    const boxes = limits.weather ? weatherBoxes(canvas.parentElement!) : [], shares = sharesOf(limits, share, ...seen.current, boxes), { cols, rows } = shares;
    weather.current = JSON.stringify(boxes);
    if (canvas.width !== cols || canvas.height !== rows) [canvas.width, canvas.height] = [cols, rows];
    const points = pen.createImageData(cols, rows);
    points.data.set(pointsOf(shares, over, share));
    pen.putImageData(points, 0, 0);
  };
  useLayoutEffect(() => {
    // Told of in the frame itself, before it is drawn: a turned device never shows the fade of before.
    const sizes = new ResizeObserver(([{ contentRect: { width, height } }]) => {
      if (!width || !height || (seen.current?.[0] === width && seen.current[1] === height)) return;
      seen.current = [width, height];
      draw.current();
    });
    sizes.observe(at.current!.parentElement!);
    return () => sizes.disconnect();
  }, []);
  useLayoutEffect(() => draw.current(), [sky?.join(), tone?.join(), limits, share, phone]);
  // The weather came, went or stands elsewhere.
  const held = !!limits.weather;
  useLayoutEffect(() => (held ? onWeather(() => { if (JSON.stringify(weatherBoxes(at.current!.parentElement!)) !== weather.current) draw.current(); }) : undefined), [held]);
  // Without a sky the colour is the theme's flat ground, and that changes with nothing else of what is given here.
  useLayoutEffect(() => {
    const watch = new window.MutationObserver(() => draw.current());
    watch.observe(document.documentElement, { attributes: true, attributeFilter: ['data-wl-theme'] });
    return () => watch.disconnect();
  }, []);
  return <canvas ref={at} className="wl-sky-ground__fade" />;
}

/**
 * The one sky behind the whole page. Without three whole colours and their tone it is the flat ground of the theme: no
 * part is guessed. React writes a colour only when it is another one, so a new reading with the same sky paints nothing.
 */
export function SkyGround({ colors, ground, picture, veil = 1, words = veil, limits, tint }: SkyGroundProps) {
  const [failed, setFailed] = useState<string | null>(null), [whole, setWhole] = useState(false);
  const shown = ownPicture(picture) && picture !== failed ? picture : null;
  const sky = Array.isArray(colors) && colors.length === 3 && colors.every(isColour) && isColour(ground) ? colors as readonly SkyColour[] : null;
  const over = shown && isColour(tint) ? tint : null;
  const mixed = (c: SkyColour) => (over ? c.map((v, i) => Math.round(v + (over[i] - v) * TINT)) : c);
  const empty = shareOf(veil), behind = Math.max(empty, shareOf(words)), fades = shown !== null && !!limits && empty < 1 && !whole && canFade();
  const most = useMemo(() => (fades ? limits!(sky && { colors: sky as unknown as [SkyColour, SkyColour, SkyColour], ground: ground! }) : null), [fades, limits, sky?.join(), sky && ground!.join()]);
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
      {!__TABLET__ && fades && <Fade sky={sky && sky.map(mixed)} tone={sky && mixed(ground!)} limits={most!} share={1 - empty} onFail={() => setWhole(true)} />}
      <div className="wl-sky-ground__veil">
        <div className="wl-sky-ground__sky" />
        <div className="wl-sky-ground__top" />
      </div>
    </div>
  );
}
