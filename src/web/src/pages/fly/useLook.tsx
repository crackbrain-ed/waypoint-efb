// A look at the whole flight while the line shows a leg of it. Only this page has it: it is not kept, not sent, and gone with the page.
import { useEffect, useLayoutEffect, useRef, useState, type ReactNode } from 'react';
import { newsOf } from '../../stage/leg.ts';
import type { StageDrawing } from '../../stage/model.ts';
import type { Snapshot } from '../../state.ts';
import { Button } from '../../ui/base/Button.tsx';
import { wholeOf, type LinePicture } from '../../ui/line/geometry.ts';

/** After so long the leg is there again, in milliseconds. */
export const LOOKS_MS = 20000;

/** `flying`: the place of the press is kept while the line has no leg. `reads`: the list of a stop is open, which would lose its stop. */
export function useLook(s: Snapshot, drawing: StageDrawing, { flying, phone, reads }: { flying: boolean; phone: boolean; reads: boolean }): { camera: LinePicture['camera'] | null; press: ReactNode } {
  const { model } = drawing.picture, whole = wholeOf(model), news = newsOf(s, drawing), [seen, setSeen] = useState<readonly string[] | null>(null), open = !!seen && !!whole && news.every((n) => seen.includes(n)), over = !!seen && !open;
  useEffect(() => { if (over) setSeen(null); }, [over]);
  useEffect(() => { if (!open || reads) return; const timer = setTimeout(() => setSeen(null), LOOKS_MS); return () => clearTimeout(timer); }, [open, reads]);
  // The list of a stop that has left the picture can't give the focus back to it.
  const place = useRef<HTMLSpanElement>(null), read = useRef(reads);
  useLayoutEffect(() => { if (read.current && !reads && document.activeElement === document.body) place.current?.querySelector('button')?.focus({ preventScroll: true }); read.current = reads; }, [reads]);
  const kept = !whole && flying && model.heights.length > 0;
  return {
    camera: open ? whole : null,
    press: (whole || kept) && <span ref={place}><Button kind={phone ? 'link' : 'quiet'} beside={phone} wide={!phone} press="line.whole" opens={open} gone={kept} onPress={() => setSeen((was) => (was ? null : news))}>{open ? 'Back to now' : 'Whole flight'}</Button></span>,
  };
}
