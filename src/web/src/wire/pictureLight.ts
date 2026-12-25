// How light a picture is: its darkest and its lightest part, read once for each picture from a small drawing of it. It is kept in memory
// only. Where the browser does not let the page read a picture, nothing is known, and the page takes the worst.

type Colour = readonly [number, number, number];
export interface Ends { darkest: Colour; lightest: Colour }

/** The drawing it is read from. */
export const WIDE = 64, HIGH = 40;
/** One part in fifty of a picture, about the ground of two or three words: the lightest one and the darkest one. */
const PART = 50;

const light = (r: number, g: number, b: number) => 0.2126 * (r / 255) ** 2.2 + 0.7152 * (g / 255) ** 2.2 + 0.0722 * (b / 255) ** 2.2;

/** The two ends of what was drawn: four numbers for each point, as a canvas gives them. */
export function endsOf(points: ArrayLike<number>): Ends | null {
  const all = Array.from({ length: Math.floor(points.length / 4) }, (_, i): Colour => [points[i * 4], points[i * 4 + 1], points[i * 4 + 2]]);
  if (!all.length) return null;
  all.sort((a, b) => light(...a) - light(...b));
  const some = Math.ceil(all.length / PART), mean = (part: Colour[]) => [0, 1, 2].map((i) => Math.round(part.reduce((sum, c) => sum + c[i], 0) / part.length)) as unknown as Colour;
  return { darkest: mean(all.slice(0, some)), lightest: mean(all.slice(-some)) };
}

const load = (src: string) => new Promise<HTMLImageElement>((ok, fail) => {
  const image = new window.Image();
  image.onload = () => ok(image);
  image.onerror = () => fail(new Error('not-loaded'));
  image.src = src;
});

function read(image: HTMLImageElement): Ends | null {
  try {
    const canvas = document.createElement('canvas');
    [canvas.width, canvas.height] = [WIDE, HIGH];
    const pen = canvas.getContext('2d', { willReadFrequently: true });
    if (!pen) return null;
    pen.drawImage(image, 0, 0, WIDE, HIGH);
    return endsOf(pen.getImageData(0, 0, WIDE, HIGH).data);
  } catch {
    return null;
  }
}

const known = new Map<string, Promise<Ends | null>>();
/** Its light, once for each id: a second question gets the first answer. One that did not load is asked for again with its next address. */
export function pictureLight(id: string, src: string): Promise<Ends | null> {
  const had = known.get(id);
  if (had) return had;
  const now = load(src).then(read, () => { known.delete(id); return null; });
  known.set(id, now);
  return now;
}
