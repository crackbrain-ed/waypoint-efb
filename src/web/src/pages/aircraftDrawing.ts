import { useEffect, useState } from 'react';
import { drawingText, types } from '../wallpaperArt.ts';
import { resolve } from '../wallpaperAircraft.ts';

const read = new Map<string, string>();

/** The shipped drawing of a type, as text: undefined while it is fetched, the plain drawing of the set for a type nobody knows, null where the file did not come. The code picks one of wayPoint's own files and goes nowhere. */
export function useAircraftDrawing(type: string | null, load: typeof drawingText = drawingText): string | null | undefined {
  const file = resolve(type, types).side.file, [, seen] = useState(0), [failed, setFailed] = useState<string | null>(null);
  useEffect(() => {
    if (read.has(file)) return;
    let gone = false;
    load(file).then((text) => { read.set(file, text); if (!gone) seen((n) => n + 1); }, () => { if (!gone) setFailed(file); });
    return () => { gone = true; };
  }, [file, load]);
  return failed === file ? null : read.get(file);
}
