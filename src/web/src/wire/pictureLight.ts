// How light a picture is: the points of it that are hardest to read on, read once for each picture from a drawing of it. They are kept in
// memory only. Where the browser does not let the page read a picture, nothing is known, and the page takes the worst.

type Colour = readonly [number, number, number];
/** The darkest and the lightest point, each as one colour. Twice: as an eye sees them alone, and as they come through the sky, where a pure red or blue counts for less. */
export type Ends = readonly Colour[];

/** The drawing it is read from: about a point for each point of a window, so that a line as thin as the stroke of a letter counts. */
export const WIDE = 1280, HIGH = 800;

const ALONE = 2.2, THROUGH = 1;
/** What each step of red, green and blue adds to the light, worked out once: a picture has a million points. */
const STEPS = [ALONE, THROUGH].map((by) => [0.2126, 0.7152, 0.0722].map((part) => Float64Array.from({ length: 256 }, (_, v) => part * (v / 255) ** by)));

/** The ends of what was drawn: four numbers for each point, as a canvas gives them. No mean is taken: a small lamp or a thin line is as bright as it is. */
export function endsOf(points: ArrayLike<number>): Ends | null {
  if (points.length < 4) return null;
  return STEPS.flatMap(([red, green, blue]) => {
    let least = Infinity, most = -Infinity, darkest = 0, lightest = 0;
    for (let i = 0; i + 3 < points.length; i += 4) {
      const light = red[points[i]] + green[points[i + 1]] + blue[points[i + 2]];
      if (light < least) { least = light; darkest = i; }
      if (light > most) { most = light; lightest = i; }
    }
    return [darkest, lightest].map((at): Colour => [points[at], points[at + 1], points[at + 2]]);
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
