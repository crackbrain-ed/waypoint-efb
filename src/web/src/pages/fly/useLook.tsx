// A look at the whole flight while the line shows a part of it. Only this page has it: it is not kept, not sent, and gone with the page.
import { useEffect, useLayoutEffect, useRef, useState, type ReactNode } from 'react';
import { newsOf } from '../../stage/leg.ts';
import type { StageDrawing } from '../../stage/model.ts';
import { wholeOf, type LinePicture } from '../../ui/line/geometry.ts';
import { LineViews } from '../../ui/line/LineViews.tsx';

/** After so long the part is there again, in milliseconds. */
export const LOOKS_MS = 20000;
const VIEWS = { label: 'Line as', phase: 'Phase', leg: 'Leg' } as const;

/** `flying`: the place of the choice is kept while the line has no part. `reads`: the list of a stop is open, which would lose its stop. */
export function useLook(told: Parameters<typeof newsOf>[0], drawing: StageDrawing, { flying, reads }: { flying: boolean; reads: boolean }): { camera: LinePicture['camera'] | null; views: ReactNode } {
  const { model } = drawing.picture, whole = wholeOf(model), news = newsOf(told, drawing), [seen, setSeen] = useState<readonly string[] | null>(null), there = !!whole, open = !!seen && there && news.every((n) => seen.includes(n)), over = !!seen && !open;
  useEffect(() => { if (over) setSeen(null); }, [over]);
  useEffect(() => { if (!open || reads) return; const timer = setTimeout(() => setSeen(null), LOOKS_MS); return () => clearTimeout(timer); }, [open, reads]);
  // The list of a stop that has left the picture can't give the focus back to it.
  const place = useRef<HTMLSpanElement>(null), read = useRef(reads), had = useRef(false);
  useLayoutEffect(() => { if (read.current && !reads && document.activeElement === document.body) place.current?.querySelector<HTMLElement>('[aria-checked="true"]')?.focus({ preventScroll: true }); read.current = reads; }, [reads]);
  // Where the choice goes with the focus on it, the page's heading takes it.
  useEffect(() => () => { if (had.current && document.activeElement === document.body) document.querySelector<HTMLElement>('main h1')?.focus(); had.current = false; }, [there]);
  return {
    camera: open ? whole : null,
    views: whole ? <span ref={place} onFocus={() => { had.current = true; }} onBlur={() => { had.current = false; }}><LineViews leg={open} words={VIEWS} onPick={(leg) => setSeen(leg ? news : null)} /></span> : flying && model.heights.length > 0 ? null : undefined,
  };
}
