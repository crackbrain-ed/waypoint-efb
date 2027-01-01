import { useContext, useEffect, useState } from 'react';
import { drawingText, types } from '../wallpaperArt.ts';
import { resolve } from '../wallpaperAircraft.ts';
import { Lost } from './Frame.tsx';

const read = new Map<string, string>();

/** The shipped drawing of a type, as text: undefined while it is fetched, the plain drawing of the set for a type nobody knows, null where the file did not come. The code picks one of wayPoint's own files and goes nowhere. */
export function useAircraftDrawing(type: string | null, load: typeof drawingText = drawingText): string | null | undefined {
  const file = resolve(type, types).side.file, [, seen] = useState(0), [failed, setFailed] = useState<string | null>(null), lost = useContext(Lost);
  useEffect(() => {
    if (read.has(file)) return;
    let gone = false;
    load(file).then((text) => { read.set(file, text); if (!gone) seen((n) => n + 1); }, () => { if (!gone) setFailed(file); });
    return () => { gone = true; };
    // One that did not come is asked for again once the core answers again.
  }, [file, load, lost]);
  return read.get(file) ?? (failed === file ? null : undefined);
}

/** The same for a line. In the tablet the line stands at once: until the drawing is there its room is empty, and where the file did not come the plain plane has the same room. */
export function useLineDrawing(type: string | null, load?: typeof drawingText): string | null | undefined {
  const drawing = useAircraftDrawing(type, load);
  return __TABLET__ && !drawing ? roomOf(type, drawing === undefined) : drawing;
}
/** A drawing as long as the type's own, with nothing in it: the line draws the plain plane for it, or nothing where it has an outline of one point. */
export function roomOf(type: string | null, empty: boolean): string {
  // The drawings are in units of 0.1 m, with 4 units beside them on each side.
  return `<svg viewBox="0 0 ${resolve(type, types).length * 10 + 8} 1">${empty ? '<path d="M0 0"/>' : ''}</svg>`;
}
