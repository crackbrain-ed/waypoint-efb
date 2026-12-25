// How light a picture is: the parts of it that are hardest to read on, read once for each picture from a small drawing of it. They are kept
// in memory only. Where the browser does not let the page read a picture, nothing is known, and the page takes the worst.

type Colour = readonly [number, number, number];
/** The darkest and the lightest part, each as one colour. Twice: as an eye sees them alone, and as they come through the sky, where a pure red or blue counts for less. */
export type Ends = readonly Colour[];

/** The drawing it is read from. */
export const WIDE = 64, HIGH = 40;
/** One part in fifty of a picture, about the ground of two or three words: the lightest one and the darkest one. */
const PART = 50;

const light = (c: Colour, by: number) => 0.2126 * (c[0] / 255) ** by + 0.7152 * (c[1] / 255) ** by + 0.0722 * (c[2] / 255) ** by;
const ALONE = 2.2, THROUGH = 1;

/** The ends of what was drawn: four numbers for each point, as a canvas gives them. */
export function endsOf(points: ArrayLike<number>): Ends | null {
  const all = Array.from({ length: Math.floor(points.length / 4) }, (_, i): Colour => [points[i * 4], points[i * 4 + 1], points[i * 4 + 2]]);
  if (!all.length) return null;
  const some = Math.ceil(all.length / PART), mean = (part: Colour[]) => [0, 1, 2].map((i) => Math.round(part.reduce((sum, c) => sum + c[i], 0) / part.length)) as unknown as Colour;
  return [ALONE, THROUGH].flatMap((by) => {
    const rising = all.map((c) => [light(c, by), c] as const).sort((a, b) => a[0] - b[0]).map(([, c]) => c);
    return [mean(rising.slice(0, some)), mean(rising.slice(-some))];
  });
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
