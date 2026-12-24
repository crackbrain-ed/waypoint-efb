import { useEffect, useState } from 'react';
import { drawingText, types } from '../wallpaperArt.ts';
import { resolveKnown } from '../wallpaperAircraft.ts';

const read = new Map<string, string>();

/** The shipped drawing of a type, as text: undefined while it is fetched, null for a type nobody knows and where it did not come. The code picks one of wayPoint's own files and goes nowhere. */
export function useAircraftDrawing(type: string | null, load: typeof drawingText = drawingText): string | null | undefined {
  const file = resolveKnown(type, types)?.side.file, [, seen] = useState(0), [failed, setFailed] = useState<string | null>(null);
  useEffect(() => {
    if (file === undefined || read.has(file)) return;
    let gone = false;
    load(file).then((text) => { read.set(file, text); if (!gone) seen((n) => n + 1); }, () => { if (!gone) setFailed(file); });
    return () => { gone = true; };
  }, [file, load]);
  return file === undefined || failed === file ? null : read.get(file);
}
