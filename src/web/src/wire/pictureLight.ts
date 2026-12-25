// How light a picture is: the points of it that are hardest to read on, read once for each picture from a drawing of it. They are kept in
// memory only. Where the browser does not let the page read a picture, nothing is known, and the page takes the worst.

type Colour = readonly [number, number, number];
/** The darkest and the lightest point, each as one colour. Twice: as an eye sees them alone, and as they come through the sky, where a pure red or blue counts for less. */
export type Ends = readonly Colour[];

/** A picture is read as large as it is kept, and no narrower than this: a line thinner than the stroke of a letter counts with its full light. A narrow, high one is not made higher than a picture can be. */
export const WIDE = 2560, HIGH = 1600, MOST_HIGH = 8192;
/** So many parts it has across, and as many down as are square. */
const PARTS = 64;
/** So many rows are read at once. Between two such pieces the page goes on. */
export const ROWS = 200;

const ALONE = 2.2, THROUGH = 1;
/** What each step of red, green and blue adds to the light, worked out once: a picture has millions of points. */
const STEPS = [ALONE, THROUGH].map((by) => [0.2126, 0.7152, 0.0722].map((part) => Array.from({ length: 256 }, (_, v) => part * (v / 255) ** by)));

/** The least and the most of red, green and blue in each part of a picture, across from the top, three numbers for each. `side`: so many points a part is wide and high. A part is never darker or lighter than these. */
export interface Parts { cols: number; rows: number; side: number; wide: number; high: number; least: Uint8ClampedArray; most: Uint8ClampedArray }
/** Goes on with the rows from `top` on. */
function furtherParts({ cols, side, least, most }: Parts, points: ArrayLike<number>, wide: number, top: number): void {
  for (let i = 0, y = top, x = 0, to = 0; i + 3 < points.length; i += 4) {
    if (x % side === 0) to = (Math.floor(y / side) * cols + x / side) * 3;
    for (let c = 0; c < 3; c++) { const v = points[i + c]; if (v < least[to + c]) least[to + c] = v; if (v > most[to + c]) most[to + c] = v; }
    if (++x === wide) { x = 0; y++; }
  }
}

interface Found { light: number; colour: Colour }
const nothing = (): Found[] => STEPS.flatMap(() => [{ light: Infinity, colour: [0, 0, 0] as const }, { light: -Infinity, colour: [0, 0, 0] as const }]);

/** Goes on with what was drawn: four numbers for each point, as a canvas gives them. No mean is taken: a small lamp or a thin line is as bright as it is. */
function further(found: Found[], points: ArrayLike<number>): void {
  STEPS.forEach(([red, green, blue], n) => {
    let least = found[2 * n].light, most = found[2 * n + 1].light, darkest = -1, lightest = -1;
    for (let i = 0; i + 3 < points.length; i += 4) {
      const light = red[points[i]] + green[points[i + 1]] + blue[points[i + 2]];
      if (light < least) { least = light; darkest = i; }
      if (light > most) { most = light; lightest = i; }
    }
    const at = (i: number): Colour => [points[i], points[i + 1], points[i + 2]];
    if (darkest >= 0) found[2 * n] = { light: least, colour: at(darkest) };
    if (lightest >= 0) found[2 * n + 1] = { light: most, colour: at(lightest) };
  });
}

/** The ends of one drawing. */
export function endsOf(points: ArrayLike<number>): Ends | null {
  if (points.length < 4) return null;
  const found = nothing();
  further(found, points);
  return found.map((f) => f.colour);
}

const load = (src: string) => new Promise<HTMLImageElement>((ok, fail) => {
  const image = new window.Image();
  image.onload = () => ok(image);
  image.onerror = () => fail(new Error('not-loaded'));
  image.src = src;
});
const pause = () => new Promise<void>((ok) => { setTimeout(ok, 0); });

async function read(id: string, image: HTMLImageElement): Promise<Ends | null> {
  try {
    const canvas = document.createElement('canvas'), { naturalWidth: w = 0, naturalHeight: h = 0 } = image;
    const by = w && h ? Math.min(Math.max(1, WIDE / w), MOST_HIGH / h) : 0, wide = by ? Math.max(1, Math.round(w * by)) : WIDE, high = by ? Math.max(1, Math.round(h * by)) : HIGH;
    [canvas.width, canvas.height] = [wide, ROWS];
    const pen = canvas.getContext('2d', { willReadFrequently: true });
    if (!pen) return null;
    const side = Math.max(1, Math.ceil(wide / PARTS)), cols = Math.ceil(wide / side), rows = Math.ceil(high / side), size = cols * rows * 3;
    const found = nothing(), parts: Parts = { cols, rows, side, wide, high, least: new Uint8ClampedArray(size).fill(255), most: new Uint8ClampedArray(size) };
    for (let top = 0; top < high; top += ROWS) {
      if (top) await pause();
      pen.drawImage(image, 0, -top, wide, high);
      const { data } = pen.getImageData(0, 0, wide, Math.min(ROWS, high - top));
      further(found, data);
      furtherParts(parts, data, wide, top);
    }
    byPart.set(id, parts);
    return found.map((f) => f.colour);
  } catch (_) {
    return null;
  }
}

/** The light of the parts of a picture that was read, by its id. */
const byPart = new Map<string, Parts>();
export const partsOf = (id: string): Parts | null => byPart.get(id) ?? null;

const known = new Map<string, Promise<Ends | null>>();
/** Its light, once for each id: a second question gets the first answer. One that did not load is asked for again with its next address. */
export function pictureLight(id: string, src: string): Promise<Ends | null> {
  const had = known.get(id);
  if (had) return had;
  const now = load(src).then((image) => read(id, image), () => { known.delete(id); return null; });
  known.set(id, now);
  return now;
}
